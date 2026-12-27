using System.Linq.Expressions;

using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeDirectory(HrmsDbContext db, EmployeeAccess access, ICurrentUser currentUser) : IEmployeeDirectory
{
    public async Task<PagedList<EmployeeListItem>> ListAsync(
        EmployeeQuery query, int pageSize = IEmployeeDirectory.PageSize, CancellationToken cancellationToken = default)
    {
        var employees = Filter(await access.VisibleEmployeesAsync(cancellationToken), query);

        var totalCount = await employees.CountAsync(cancellationToken);
        var page = Math.Clamp(query.Page, 1, PagedList<EmployeeListItem>.PageCountFor(totalCount, pageSize));

        var rows =
            from employee in employees
            join department in db.Departments on employee.DepartmentId equals department.Id
            join position in db.Positions on employee.PositionId equals position.Id
            select new Row { Employee = employee, Department = department.NameEn, Position = position.TitleEn };

        // Without the second key, rows with equal values could move between pages.
        var items = await Sort(rows, query)
            .ThenBy(row => row.Employee.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new EmployeeListItem(
                row.Employee.Id,
                row.Employee.EmployeeNumber,
                row.Employee.FirstNameEn + " " + row.Employee.LastNameEn,
                row.Department,
                row.Position,
                row.Employee.EmploymentStatus,
                row.Employee.HireDate))
            .ToListAsync(cancellationToken);

        return new PagedList<EmployeeListItem>(items, totalCount, page, pageSize);
    }

    public async Task<EmployeeProfile?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        var visible = await access.VisibleEmployeesAsync(cancellationToken);
        return await LoadProfileAsync(visible.Where(e => e.Id == id), cancellationToken);
    }

    public async Task<EmployeeProfile?> FindOwnAsync(CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId;
        return userId is null
            ? null
            : await LoadProfileAsync(db.Employees.Where(e => e.IdentityUserId == userId), cancellationToken);
    }

    private static IQueryable<Employee> Filter(IQueryable<Employee> employees, EmployeeQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = query.Search.Trim();
            employees = employees.Where(e =>
                e.EmployeeNumber.Contains(text)
                || (e.FirstNameEn + " " + e.LastNameEn).Contains(text)
                || (e.FirstNameAr + " " + e.LastNameAr).Contains(text)
                || e.WorkEmail.Contains(text));
        }

        if (query.DepartmentId is not null)
        {
            employees = employees.Where(e => e.DepartmentId == query.DepartmentId);
        }

        return query.Status switch
        {
            EmployeeStatusFilter.All => employees,
            EmployeeStatusFilter.Active => employees.Where(e => e.EmploymentStatus == EmploymentStatus.Active),
            EmployeeStatusFilter.Probation => employees.Where(e => e.EmploymentStatus == EmploymentStatus.Probation),
            EmployeeStatusFilter.Suspended => employees.Where(e => e.EmploymentStatus == EmploymentStatus.Suspended),
            EmployeeStatusFilter.Terminated => employees.Where(e => e.EmploymentStatus == EmploymentStatus.Terminated),
            _ => employees.Where(e => e.EmploymentStatus != EmploymentStatus.Terminated),
        };
    }

    // Only the columns named here can be sorted; text from the address never reaches the query.
    private static IOrderedQueryable<Row> Sort(IQueryable<Row> rows, EmployeeQuery query)
    {
        return query.Sort switch
        {
            EmployeeSort.Name => By(row => row.Employee.FirstNameEn + " " + row.Employee.LastNameEn),
            EmployeeSort.Department => By(row => row.Department),
            EmployeeSort.Position => By(row => row.Position),
            EmployeeSort.Status => By(row => row.Employee.EmploymentStatus),
            EmployeeSort.HireDate => By(row => row.Employee.HireDate),
            _ => By(row => row.Employee.EmployeeNumber),
        };

        IOrderedQueryable<Row> By<TKey>(Expression<Func<Row, TKey>> column) =>
            query.Descending ? rows.OrderByDescending(column) : rows.OrderBy(column);
    }

    private async Task<EmployeeProfile?> LoadProfileAsync(IQueryable<Employee> employees, CancellationToken cancellationToken)
    {
        // Why someone was suspended or left is for HR and the Auditor. Others see only the status.
        var canSeeReasons = currentUser.HasPermission(Permissions.ViewAllEmployees);

        var profile = await (
            from employee in employees
            join department in db.Departments on employee.DepartmentId equals department.Id
            join position in db.Positions on employee.PositionId equals position.Id
            select new EmployeeProfile(
                employee.Id,
                employee.EmployeeNumber,
                employee.FirstNameEn,
                employee.LastNameEn,
                employee.FirstNameAr,
                employee.LastNameAr,
                employee.WorkEmail,
                employee.Phone,
                employee.WorkLocation,
                department.NameEn,
                position.TitleEn,
                db.Employees
                    .Where(manager => manager.Id == employee.ManagerEmployeeId)
                    .Select(manager => manager.FirstNameEn + " " + manager.LastNameEn)
                    .SingleOrDefault(),
                employee.EmploymentStatus,
                employee.EmploymentType,
                employee.HireDate,
                employee.ContractEndDate,
                employee.EndDate,
                canSeeReasons ? employee.SuspensionReason : null,
                canSeeReasons
                    ? employee.Suspensions.Where(s => s.EndedOn == null).Select(s => s.PlannedLastDay).SingleOrDefault()
                    : null,
                canSeeReasons ? employee.TerminationReason : null,
                canSeeReasons ? employee.TerminationNote : null,
                employee.PhotoPath != null,
                EF.Property<byte[]>(employee, EntityTypeBuilderExtensions.RowVersion)))
            .SingleOrDefaultAsync(cancellationToken);

        return profile is null
            ? null
            : profile with { History = await LoadHistoryAsync(profile.Id, cancellationToken) };
    }

    private async Task<IReadOnlyList<EmploymentPeriod>> LoadHistoryAsync(int employeeId, CancellationToken cancellationToken) =>
        await (
            // Deleted rows too: the history keeps the name of a manager who was deleted later.
            from period in db.EmploymentHistory.IgnoreQueryFilters()
            join department in db.Departments on period.DepartmentId equals department.Id
            join position in db.Positions on period.PositionId equals position.Id
            where period.EmployeeId == employeeId
            orderby period.StartDate descending
            select new EmploymentPeriod(
                period.ChangeReason,
                department.NameEn,
                position.TitleEn,
                db.Employees
                    .Where(manager => manager.Id == period.ManagerEmployeeId)
                    .Select(manager => manager.FirstNameEn + " " + manager.LastNameEn)
                    .SingleOrDefault(),
                period.StartDate,
                period.EndDate))
            .ToListAsync(cancellationToken);

    private sealed class Row
    {
        public required Employee Employee { get; init; }

        public required string Department { get; init; }

        public required string Position { get; init; }
    }
}
