using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

/// <summary>
/// What an employee leaves behind when they leave a department, by a transfer or because their service ends:
/// the management of the department, and the people who report to them.
/// </summary>
internal sealed class DepartmentHandover(HrmsDbContext db)
{
    public async Task<IReadOnlyList<ReportsManagerOption>> ListOptionsAsync(
        int employeeId, CancellationToken cancellationToken)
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

    /// <summary>Changes the tracked records; the caller saves them together with its own change.</summary>
    public async Task PrepareAsync(
        int employeeId, int departmentId, DateOnly date, int? reportsManagerEmployeeId, CancellationToken cancellationToken)
    {
        var department = await db.Departments.SingleAsync(d => d.Id == departmentId, cancellationToken);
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

        var newManagerId = reportsManagerEmployeeId
            ?? throw new DomainException(UserMessages.ReportsNeedAManager, nameof(ServiceEnd.ReportsManagerEmployeeId));

        if (newManagerId != Handover.NoManager)
        {
            // The database still has the old departments here, because nothing is saved yet.
            var managers = await LoadManagersAsync(departmentId, cancellationToken);
            if (!managers.ContainsKey(newManagerId) || !CanTakeOver(newManagerId, employeeId, managers))
            {
                throw new DomainException(UserMessages.ReportsManagerNotAvailable, nameof(ServiceEnd.ReportsManagerEmployeeId));
            }
        }

        foreach (var report in reports)
        {
            // When one of the reports takes over, that person has no manager until HR chooses one.
            int? managerId = newManagerId == Handover.NoManager || newManagerId == report.Id ? null : newManagerId;

            // A report who started on or after that date changes on their second day at the earliest.
            var startedOn = report.History.Single(h => h.IsCurrent).StartDate;
            var changeDate = date > startedOn ? date : startedOn.AddDays(1);

            report.ChangeAssignment(
                report.DepartmentId, report.PositionId, managerId, changeDate, EmploymentChangeReason.ManagerChange);
        }
    }

    /// <summary>Whether the person reports to the boss, directly or through others in the department.</summary>
    public async Task<bool> IsUnderAsync(int personId, int bossId, int departmentId, CancellationToken cancellationToken) =>
        IsUnder(personId, bossId, await LoadManagersAsync(departmentId, cancellationToken));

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
