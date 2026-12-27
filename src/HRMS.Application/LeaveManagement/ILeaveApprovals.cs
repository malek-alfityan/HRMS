using HRMS.Application.Common;
using HRMS.Domain.LeaveManagement;

namespace HRMS.Application.LeaveManagement;

/// <param name="SubmittedAt">Company time.</param>
public sealed record WaitingLeave(
    int Id,
    string EmployeeName,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    int WorkingDays,
    LeaveRequestStatus Status,
    DateTime SubmittedAt);

/// <param name="Decision">What this user decided.</param>
/// <param name="Status">Where the request is now: HR may have decided after the manager.</param>
public sealed record DecidedLeave(
    int Id,
    string EmployeeName,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    int WorkingDays,
    LeaveDecision Decision,
    LeaveRequestStatus Status);

/// <summary>What helps to decide.</summary>
/// <param name="DaysLeft">Null for a type without a balance, or when there is no balance for that year.</param>
/// <param name="ColleaguesOnLeave">On the busiest day of the period. Null when the type has no department limit.</param>
/// <param name="DepartmentLimit">How many people of the department may be on leave on the same day.</param>
public sealed record LeaveApprovalFacts(decimal? DaysLeft, int? ColleaguesOnLeave, int? DepartmentLimit);

/// <param name="Facts">Only while this user can decide.</param>
/// <param name="WaitsForEmployeeToReturn">The employee is suspended, so nobody can decide now.</param>
public sealed record LeaveApprovalDetails(
    LeaveRequestItem Request,
    string EmployeeNumber,
    string EmployeeName,
    string Department,
    string? Reason,
    DateTime SubmittedAt,
    IReadOnlyList<LeaveDecisionItem> Decisions,
    LeaveApprovalFacts? Facts,
    bool WaitsForEmployeeToReturn,
    byte[] RowVersion)
{
    public bool CanDecide => Facts is not null;
}

/// <summary>
/// Decisions on leave requests (UC-20, UC-21). Every user reaches only the requests they may decide or have decided.
/// A broken rule throws DomainException with a message for the user.
/// </summary>
public interface ILeaveApprovals
{
    const int PageSize = 20;

    /// <summary>The requests that wait for this user, the closest first day first.</summary>
    Task<IReadOnlyList<WaitingLeave>> ListWaitingAsync(CancellationToken cancellationToken = default);

    /// <summary>What this user decided, newest first. A page number past the end gives the last page.</summary>
    Task<PagedList<DecidedLeave>> ListDecidedAsync(int page, CancellationToken cancellationToken = default);

    /// <returns>Null when there is no such request, or this user may not see it.</returns>
    Task<LeaveApprovalDetails?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>The final approval checks the rules again and deducts the balance, all in one transaction.</summary>
    /// <returns>False when there is no such request, or this user may not see it.</returns>
    Task<bool> ApproveAsync(int id, string? comment, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <param name="reason">Required; the employee can read it.</param>
    /// <returns>False when there is no such request, or this user may not see it.</returns>
    Task<bool> RejectAsync(int id, string? reason, byte[] rowVersion, CancellationToken cancellationToken = default);
}
