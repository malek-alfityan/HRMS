using HRMS.Domain.Employees;

namespace HRMS.Application.Employees;

/// <param name="Note">Required, except for retirement.</param>
/// <param name="ReportsManagerEmployeeId">Needed only when the employee has direct reports; see <see cref="Handover"/>.</param>
public sealed record ServiceEnd(
    DateOnly LastWorkingDay, TerminationReason Reason, string? Note, int? ReportsManagerEmployeeId);

/// <summary>
/// Activate, suspend, end service and renew the contract (UC-07 to UC-09). Each method returns false when there is no
/// such employee, and fails with a conflict when someone else saved the record after the user opened it.
/// A suspended or former employee cannot sign in; see IEmployeeSummaries.IsSignInBlockedAsync.
/// </summary>
public interface IEmployeeStatusChanges
{
    /// <summary>Ends the probation, or brings a suspended employee back.</summary>
    Task<bool> ActivateAsync(int employeeId, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <param name="lastDay">The employee comes back by themselves on the next day. Null: they stay suspended until HR activates them.</param>
    Task<bool> SuspendAsync(
        int employeeId, string reason, DateOnly? lastDay, byte[] rowVersion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Permanent. The department stops having the employee as its manager, and their direct reports get the chosen
    /// new manager. Everything is saved together or not at all.
    /// </summary>
    Task<bool> EndServiceAsync(int employeeId, ServiceEnd end, byte[] rowVersion, CancellationToken cancellationToken = default);

    Task<bool> RenewContractAsync(
        int employeeId, DateOnly newContractEndDate, byte[] rowVersion, CancellationToken cancellationToken = default);
}
