namespace HRMS.Application.Notifications.Contracts;

/// <summary>The texts a notification can have. The Web project writes each one in the reader's language.</summary>
public static class NotificationKeys
{
    /// <summary>For the manager and HR: this employee forgot to check out.</summary>
    public const string MissingCheckOut = "Attendance.MissingCheckOut";

    /// <summary>For HR: the contract of this employee ends soon.</summary>
    public const string ContractEnding = "Employees.ContractEnding";

    /// <summary>For the manager or HR: this request waits for their decision.</summary>
    public const string LeaveWaiting = "Leave.Waiting";

    /// <summary>For the employee who requested the leave.</summary>
    public const string OwnLeaveApproved = "Leave.OwnApproved";

    public const string OwnLeaveRejected = "Leave.OwnRejected";

    /// <summary>For the employee: a holiday was added inside their approved leave, so it costs fewer days.</summary>
    public const string OwnLeaveHolidayAdded = "Leave.OwnHolidayAdded";

    /// <summary>For the employee: that holiday was deleted, so the day counts as leave again.</summary>
    public const string OwnLeaveHolidayDeleted = "Leave.OwnHolidayDeleted";

    /// <summary>For the employee: they were suspended during approved leave, so those days are back in the balance.</summary>
    public const string OwnLeaveSuspended = "Leave.OwnSuspended";

    /// <summary>For the employee who forgot.</summary>
    public const string OwnMissingCheckOut = "Attendance.OwnMissingCheckOut";
}
