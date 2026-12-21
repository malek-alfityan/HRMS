namespace HRMS.Domain.LeaveManagement;

public enum LeaveRequestStatus
{
    /// <summary>Waiting for the direct manager.</summary>
    PendingManager = 1,

    /// <summary>Waiting for HR (after the manager approved, or directly when there is no manager).</summary>
    PendingHr = 2,
    Approved = 3,
    Rejected = 4,

    /// <summary>Cancelled by the employee before anyone decided.</summary>
    Cancelled = 5,
}
