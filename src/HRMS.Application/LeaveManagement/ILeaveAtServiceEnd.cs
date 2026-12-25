namespace HRMS.Application.LeaveManagement;

/// <param name="PendingCancelled">Requests of the employee that still wait for an answer.</param>
/// <param name="ApprovedCancelled">Approved leave without a working day up to the last working day.</param>
/// <param name="ShortenedFrom">The old last day of the approved leave that now ends on the last working day; null when there is none.</param>
/// <param name="ReturnedDays">Days that go back to the leave balance.</param>
public sealed record LeaveAtServiceEnd(int PendingCancelled, int ApprovedCancelled, DateOnly? ShortenedFrom, int ReturnedDays);

public interface ILeaveAtServiceEnd
{
    /// <summary>What ending the service on this day would do to the leave of the employee. Changes nothing.</summary>
    Task<LeaveAtServiceEnd> PreviewAsync(int employeeId, DateOnly lastWorkingDay, CancellationToken cancellationToken = default);
}
