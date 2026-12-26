using System.Linq.Expressions;

using HRMS.Application.Common;
using HRMS.Application.Reporting;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Reporting;

internal sealed class EmployeeReports(HrmsDbContext db, ReportScope scope, CompanyClock clock) : IEmployeeReports
{
    public async Task<PagedList<EmployeeReportRow>> ListDirectoryAsync(
        DirectoryQuery query, CancellationToken cancellationToken = default)
    {
        var employees = InDepartment(await scope.EmployeesAsync(cancellationToken), query.DepartmentId);

        if (query.PositionId is not null)
        {
            employees = employees.Where(e => e.PositionId == query.PositionId);
        }

        if (query.Type is not null)
        {
            employees = employees.Where(e => e.EmploymentType == query.Type);
        }

        var onLeave = db.EmployeesOnLeave(clock.Today);

        employees = query.Status switch
        {
            DirectoryStatus.All => employees,
            DirectoryStatus.Active => employees.Where(e => e.EmploymentStatus == EmploymentStatus.Active),
            DirectoryStatus.Probation => employees.Where(e => e.EmploymentStatus == EmploymentStatus.Probation),
            DirectoryStatus.OnLeave => employees.Working().Where(e => onLeave.Contains(e.Id)),
            DirectoryStatus.Suspended => employees.Where(e => e.EmploymentStatus == EmploymentStatus.Suspended),
            DirectoryStatus.Terminated => employees.Where(e => e.EmploymentStatus == EmploymentStatus.Terminated),
            _ => employees.Where(e => e.EmploymentStatus != EmploymentStatus.Terminated),
        };

        return await ToPageAsync(employees, query.Sort, query.Descending, query.Page, cancellationToken);
    }

    public async Task<IReadOnlyList<PositionHeadcount>> CountByPositionAsync(
        int? departmentId, CancellationToken cancellationToken = default)
    {
        var employees = InDepartment(await scope.EmployeesAsync(cancellationToken), departmentId);

        return await (
            from employee in employees.Working()
            join department in db.Departments on employee.DepartmentId equals department.Id
            join position in db.Positions on employee.PositionId equals position.Id
            group employee by new { DepartmentId = department.Id, Department = department.NameEn, position.Id, position.TitleEn } into members
            orderby members.Key.Department, members.Key.DepartmentId, members.Key.TitleEn, members.Key.Id
            select new PositionHeadcount(
                members.Key.DepartmentId,
                members.Key.Department,
                members.Key.TitleEn,
                members.Count(e => e.EmploymentStatus == EmploymentStatus.Active),
                members.Count(e => e.EmploymentStatus == EmploymentStatus.Probation)))
            .ToListAsync(cancellationToken);
    }

    public async Task<PagedList<EmployeeReportRow>> ListNewHiresAsync(
        NewHiresQuery query, CancellationToken cancellationToken = default)
    {
        var employees = InDepartment(await scope.EmployeesAsync(cancellationToken), query.DepartmentId)
            .HiredIn(query.From, query.To);

        return await ToPageAsync(employees, query.Sort, query.Descending, query.Page, cancellationToken);
    }

    private static IQueryable<Employee> InDepartment(IQueryable<Employee> employees, int? departmentId) =>
        departmentId is null ? employees : employees.Where(e => e.DepartmentId == departmentId);

    private async Task<PagedList<EmployeeReportRow>> ToPageAsync(
        IQueryable<Employee> employees, EmployeeReportSort sort, bool descending, int page, CancellationToken cancellationToken)
    {
        const int pageSize = IEmployeeReports.PageSize;
        var totalCount = await employees.CountAsync(cancellationToken);
        page = Math.Clamp(page, 1, PagedList<EmployeeReportRow>.PageCountFor(totalCount, pageSize));
        var onLeave = db.EmployeesOnLeave(clock.Today);

        var rows =
            from employee in employees
            join department in db.Departments on employee.DepartmentId equals department.Id
            join position in db.Positions on employee.PositionId equals position.Id
            select new Row { Employee = employee, Department = department.NameEn, Position = position.TitleEn };

        // Without the second key, rows with equal values could move between pages.
        var items = await Sort(rows, sort, descending)
            .ThenBy(row => row.Employee.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new EmployeeReportRow(
                row.Employee.Id,
                row.Employee.EmployeeNumber,
                row.Employee.FirstNameEn + " " + row.Employee.LastNameEn,
                row.Department,
                row.Position,
                db.Employees
                    .Where(manager => manager.Id == row.Employee.ManagerEmployeeId)
                    .Select(manager => manager.FirstNameEn + " " + manager.LastNameEn)
                    .SingleOrDefault(),
                row.Employee.WorkEmail,
                row.Employee.EmploymentType,
                row.Employee.EmploymentStatus,
                (row.Employee.EmploymentStatus == EmploymentStatus.Active || row.Employee.EmploymentStatus == EmploymentStatus.Probation)
                    && onLeave.Contains(row.Employee.Id),
                row.Employee.HireDate))
            .ToListAsync(cancellationToken);

        return new PagedList<EmployeeReportRow>(items, totalCount, page, pageSize);
    }

    // Only the columns named here can be sorted; text from the address never reaches the query.
    private static IOrderedQueryable<Row> Sort(IQueryable<Row> rows, EmployeeReportSort sort, bool descending)
    {
        return sort switch
        {
            EmployeeReportSort.Name => By(row => row.Employee.FirstNameEn + " " + row.Employee.LastNameEn),
            EmployeeReportSort.Department => By(row => row.Department),
            EmployeeReportSort.Position => By(row => row.Position),
            EmployeeReportSort.HireDate => By(row => row.Employee.HireDate),
            EmployeeReportSort.Status => By(row => row.Employee.EmploymentStatus),
            _ => By(row => row.Employee.EmployeeNumber),
        };

        IOrderedQueryable<Row> By<TKey>(Expression<Func<Row, TKey>> column) =>
            descending ? rows.OrderByDescending(column) : rows.OrderBy(column);
    }

    private sealed class Row
    {
        public required Employee Employee { get; init; }

        public required string Department { get; init; }

        public required string Position { get; init; }
    }
}
