using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeAssignments(HrmsDbContext db, AssignmentRules rules, CompanyClock clock) : IEmployeeAssignments
{
    public Task<CurrentAssignment?> FindCurrentAsync(int employeeId, CancellationToken cancellationToken = default) =>
        (from employee in db.Employees
         join department in db.Departments on employee.DepartmentId equals department.Id
         join position in db.Positions on employee.PositionId equals position.Id
         where employee.Id == employeeId && employee.EmploymentStatus != EmploymentStatus.Terminated
         select new CurrentAssignment(
             employee.EmployeeNumber,
             employee.FirstNameEn + " " + employee.LastNameEn,
             department.Id,
             department.NameEn,
             position.Id,
             position.TitleEn,
             employee.ManagerEmployeeId,
             db.Employees
                 .Where(manager => manager.Id == employee.ManagerEmployeeId)
                 .Select(manager => manager.FirstNameEn + " " + manager.LastNameEn)
                 .SingleOrDefault(),
             db.EmploymentHistory.Where(h => h.EmployeeId == employeeId && h.EndDate == null).Select(h => h.StartDate).Single(),
             db.Employees.Count(e => e.ManagerEmployeeId == employeeId && e.EmploymentStatus != EmploymentStatus.Terminated),
             department.ManagerEmployeeId == employeeId,
             EF.Property<byte[]>(employee, EntityTypeBuilderExtensions.RowVersion)))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ReportsManagerOption>> ListReportsManagerOptionsAsync(
        int employeeId, CancellationToken cancellationToken = default)
    {
        var departmentId = await db.Employees
            .Where(e => e.Id == employeeId)
            .Select(e => e.DepartmentId)
            .SingleOrDefaultAsync(cancellationToken);
        var managers = await LoadManagersAsync(departmentId, cancellationToken);
        var colleagues = await db.Employees
            .Where(e => e.DepartmentId == departmentId && e.EmploymentStatus != EmploymentStatus.Terminated)
            .OrderBy(e => e.FirstNameEn)
            .ThenBy(e => e.LastNameEn)
            .Select(e => new ReportsManagerOption(e.Id, e.FirstNameEn + " " + e.LastNameEn, e.EmployeeNumber))
            .ToListAsync(cancellationToken);

        return [.. colleagues.Where(c => CanTakeOver(c.EmployeeId, employeeId, managers))];
    }

    public async Task<bool> ChangeAsync(
        int employeeId, AssignmentChange change, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees
            .Include(e => e.History)
            .SingleOrDefaultAsync(e => e.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return false;
        }

        // Compare with the version the user opened, not with the one read just now.
        db.Entry(employee).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;

        if (change.EffectiveDate > clock.Today)
        {
            throw new DomainException(UserMessages.EffectiveDateInFuture, nameof(change.EffectiveDate));
        }

        await EnsureNewAssignmentFitsAsync(employee, change, cancellationToken);

        var oldDepartmentId = employee.DepartmentId;
        employee.ChangeAssignment(
            change.DepartmentId, change.PositionId, change.ManagerEmployeeId, change.EffectiveDate, change.Reason);

        if (change.DepartmentId != oldDepartmentId)
        {
            await HandOverDepartmentAsync(employeeId, oldDepartmentId, change, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task EnsureNewAssignmentFitsAsync(
        Employee employee, AssignmentChange change, CancellationToken cancellationToken)
    {
        var isNewDepartment = change.DepartmentId != employee.DepartmentId;

        if (isNewDepartment)
        {
            await rules.EnsureDepartmentIsActiveAsync(change.DepartmentId, cancellationToken);
        }

        // Someone who keeps an inactive position can still get another manager.
        if (isNewDepartment || change.PositionId != employee.PositionId)
        {
            await rules.EnsurePositionFitsAsync(change.PositionId, change.DepartmentId, cancellationToken);
        }

        if (change.ManagerEmployeeId is not { } managerId)
        {
            return;
        }

        await rules.EnsureManagerFitsAsync(managerId, change.DepartmentId, cancellationToken);

        if (managerId == employee.Id
            || IsUnder(managerId, employee.Id, await LoadManagersAsync(change.DepartmentId, cancellationToken)))
        {
            throw new DomainException(UserMessages.ManagerReportsToEmployee, nameof(change.ManagerEmployeeId));
        }
    }

    /// <summary>What the employee leaves behind: the management of the department, and the people who reported to them.</summary>
    private async Task HandOverDepartmentAsync(
        int employeeId, int oldDepartmentId, AssignmentChange change, CancellationToken cancellationToken)
    {
        var department = await db.Departments.SingleAsync(d => d.Id == oldDepartmentId, cancellationToken);
        if (department.ManagerEmployeeId == employeeId)
        {
            department.RemoveManager();
        }

        var reports = await db.Employees
            .Include(e => e.History)
            .Where(e => e.ManagerEmployeeId == employeeId && e.EmploymentStatus != EmploymentStatus.Terminated)
            .ToListAsync(cancellationToken);
        if (reports.Count == 0)
        {
            return;
        }

        var newManagerId = change.ReportsManagerEmployeeId
            ?? throw new DomainException(UserMessages.ReportsNeedAManager, nameof(change.ReportsManagerEmployeeId));

        if (newManagerId != AssignmentChange.NoManager)
        {
            // The database still has the old departments here, because nothing is saved yet.
            var managers = await LoadManagersAsync(oldDepartmentId, cancellationToken);
            if (!managers.ContainsKey(newManagerId) || !CanTakeOver(newManagerId, employeeId, managers))
            {
                throw new DomainException(UserMessages.ReportsManagerNotAvailable, nameof(change.ReportsManagerEmployeeId));
            }
        }

        foreach (var report in reports)
        {
            // When one of the reports takes over, that person has no manager until HR chooses one.
            int? managerId = newManagerId == AssignmentChange.NoManager || newManagerId == report.Id ? null : newManagerId;

            // A report who started on or after the effective date changes on their second day at the earliest.
            var startedOn = report.History.Single(h => h.IsCurrent).StartDate;
            var date = change.EffectiveDate > startedOn ? change.EffectiveDate : startedOn.AddDays(1);

            report.ChangeAssignment(
                report.DepartmentId, report.PositionId, managerId, date, EmploymentChangeReason.ManagerChange);
        }
    }

    /// <summary>The current employees of a department, each with their direct manager.</summary>
    private Task<Dictionary<int, int?>> LoadManagersAsync(int departmentId, CancellationToken cancellationToken) =>
        db.Employees
            .Where(e => e.DepartmentId == departmentId && e.EmploymentStatus != EmploymentStatus.Terminated)
            .Select(e => new { e.Id, e.ManagerEmployeeId })
            .ToDictionaryAsync(e => e.Id, e => e.ManagerEmployeeId, cancellationToken);

    // A direct report may take over. Someone lower may not: their own manager would then report to them.
    private static bool CanTakeOver(int candidateId, int employeeId, Dictionary<int, int?> managers) =>
        candidateId != employeeId
        && (managers[candidateId] == employeeId || !IsUnder(candidateId, employeeId, managers));

    /// <summary>Whether the person reports to the boss, directly or through others.</summary>
    private static bool IsUnder(int personId, int bossId, Dictionary<int, int?> managers)
    {
        var seen = new HashSet<int>();

        for (int? id = personId; id is not null && seen.Add(id.Value); id = managers.GetValueOrDefault(id.Value))
        {
            if (managers.GetValueOrDefault(id.Value) == bossId)
            {
                return true;
            }
        }

        return false;
    }
}
