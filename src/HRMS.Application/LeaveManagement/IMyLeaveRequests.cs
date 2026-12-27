using HRMS.Application.Common;
using HRMS.Domain.LeaveManagement;

namespace HRMS.Application.LeaveManagement;

/// <summary>What the employee types in the request form.</summary>
public sealed record LeaveRequestInput(int LeaveTypeId, DateOnly StartDate, DateOnly EndDate, string? Reason);

public sealed record SubmittedLeave(int Id, int WorkingDays);

/// <summary>What the employee can request in one year.</summary>
/// <param name="AvailableDays">What can still be requested: the days left without the days in pending requests. Null when there is no balance yet.</param>
/// <param name="PendingDays">Days in requests that wait for an answer.</param>
public sealed record LeaveYear(int Year, decimal? AvailableDays, int PendingDays);

/// <summary>A leave type in the request form.</summary>
/// <param name="Years">Every year that a request can be in: last year, this year and the next one. Empty for a type without a balance.</param>
public sealed record LeaveChoice(int LeaveTypeId, string Name, bool UsesBalance, IReadOnlyList<LeaveYear> Years);

public sealed record LeaveRequestItem(
    int Id, string LeaveType, DateOnly StartDate, DateOnly EndDate, int WorkingDays, LeaveRequestStatus Status);

/// <summary>One answer to a request.</summary>
/// <param name="DecidedAt">Company time.</param>
public sealed record LeaveDecisionItem(
    LeaveApprovalStage Stage, string Approver, LeaveDecision Decision, string? Comment, DateTime DecidedAt);

/// <param name="SubmittedAt">Company time.</param>
/// <param name="CanChange">Nobody has answered yet, so the employee may edit or cancel it.</param>
public sealed record LeaveRequestDetails(
    LeaveRequestItem Request,
    int LeaveTypeId,
    string? Reason,
    DateTime SubmittedAt,
    IReadOnlyList<LeaveDecisionItem> Decisions,
    bool CanChange,
    byte[] RowVersion);

/// <summary>
/// The signed-in employee's own leave requests (UC-18, UC-19). The employee comes from the login, never from the page,
/// so nobody can read or change the request of someone else. A broken rule throws DomainException with a message for the user.
/// </summary>
public interface IMyLeaveRequests
{
    const int PageSize = 20;

    /// <summary>The types that can be requested now.</summary>
    /// <param name="requestId">When editing: its type stays in the list, and its own days are not counted as pending.</param>
    Task<IReadOnlyList<LeaveChoice>> ListChoicesAsync(int? requestId = null, CancellationToken cancellationToken = default);

    /// <summary>Latest first day first. A page number past the end gives the last page.</summary>
    Task<PagedList<LeaveRequestItem>> ListAsync(int page = 1, int pageSize = PageSize, CancellationToken cancellationToken = default);

    /// <returns>Null when this user has no such request.</returns>
    Task<LeaveRequestDetails?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <returns>Null when the user is not a working employee.</returns>
    Task<SubmittedLeave?> SubmitAsync(LeaveRequestInput input, CancellationToken cancellationToken = default);

    /// <summary>All the rules are checked again.</summary>
    /// <returns>False when this user has no such request.</returns>
    Task<bool> UpdateAsync(int id, LeaveRequestInput input, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <returns>False when this user has no such request.</returns>
    Task<bool> CancelAsync(int id, byte[] rowVersion, CancellationToken cancellationToken = default);
}
