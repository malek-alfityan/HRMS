namespace HRMS.Application.Notifications.Contracts;

/// <summary>The texts a notification can have. The Web project writes each one in the reader's language.</summary>
public static class NotificationKeys
{
    /// <summary>For the manager and HR: this employee forgot to check out.</summary>
    public const string MissingCheckOut = "Attendance.MissingCheckOut";

    /// <summary>For the manager or HR: this request waits for their decision.</summary>
    public const string LeaveWaiting = "Leave.Waiting";

    /// <summary>For the employee who requested the leave.</summary>
    public const string OwnLeaveApproved = "Leave.OwnApproved";

    public const string OwnLeaveRejected = "Leave.OwnRejected";

    /// <summary>For the employee who forgot.</summary>
    public const string OwnMissingCheckOut = "Attendance.OwnMissingCheckOut";
}
