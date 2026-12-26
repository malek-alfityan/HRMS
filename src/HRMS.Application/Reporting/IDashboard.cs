using HRMS.Domain.Employees;

namespace HRMS.Application.Reporting;

public sealed record DepartmentHeadcount(string Department, int Employees);

/// <summary>How many employees there are now. What each number means is in docs/decisions/0003.</summary>
/// <param name="ByStatus">Every status, also those without employees.</param>
/// <param name="OnLeave">The active employees with approved leave today. They are part of <see cref="Active"/>.</param>
/// <param name="ActiveByDepartment">Largest first, only departments with active employees. The numbers add up to <see cref="Active"/>.</param>
public sealed record Headcount(
    IReadOnlyDictionary<EmploymentStatus, int> ByStatus, int OnLeave, IReadOnlyList<DepartmentHeadcount> ActiveByDepartment)
{
    /// <summary>The active employees: Active and Probation.</summary>
    public int Active => ByStatus[EmploymentStatus.Active] + ByStatus[EmploymentStatus.Probation];
}

/// <summary>Leave requests without a final answer.</summary>
public sealed record PendingLeave(int ForManager, int ForHr)
{
    public int Total => ForManager + ForHr;
}

/// <summary>Attendance in a period. The days of all employees are added up: 3 employees who came 2 days are 6 days present.</summary>
/// <param name="Missing">Work hours that were not done on past days with a check-in, without part-time employees.</param>
/// <param name="MissingCheckOuts">Records without a check-out; the hours of their days are not known.</param>
public sealed record AttendanceTotals(
    int DaysPresent, int DaysLate, int DaysAbsent, int DaysOnLeave, int DaysSuspended, TimeSpan Worked, TimeSpan Missing, int MissingCheckOuts)
{
    public static readonly AttendanceTotals None = new(0, 0, 0, 0, 0, TimeSpan.Zero, TimeSpan.Zero, 0);

    public static AttendanceTotals Sum(IEnumerable<AttendanceTotals> totals) =>
        totals.Aggregate(None, (sum, next) => new AttendanceTotals(
            sum.DaysPresent + next.DaysPresent,
            sum.DaysLate + next.DaysLate,
            sum.DaysAbsent + next.DaysAbsent,
            sum.DaysOnLeave + next.DaysOnLeave,
            sum.DaysSuspended + next.DaysSuspended,
            sum.Worked + next.Worked,
            sum.Missing + next.Missing,
            sum.MissingCheckOuts + next.MissingCheckOuts));
}

/// <summary>
/// The numbers of the dashboard (FR-07). HR and the Auditor get the whole company; a department manager gets
/// the employees who report to them, without the manager.
/// </summary>
public interface IDashboard
{
    Task<Headcount> CountEmployeesAsync(CancellationToken cancellationToken = default);

    Task<PendingLeave> CountPendingLeaveAsync(CancellationToken cancellationToken = default);

    /// <summary>The employees with a hire date from <paramref name="from"/> to <paramref name="to"/>, both included, even if they left later.</summary>
    Task<int> CountNewHiresAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    Task<AttendanceTotals> CountAttendanceAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}
