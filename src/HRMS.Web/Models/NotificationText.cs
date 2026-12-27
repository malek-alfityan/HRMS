using HRMS.Application.Notifications;
using HRMS.Application.Notifications.Contracts;

namespace HRMS.Web.Models;

/// <summary>The words of each notification, in one place so the Arabic version can be added later.</summary>
public static class NotificationText
{
    public static string For(NotificationItem item) => item.MessageKey switch
    {
        NotificationKeys.MissingCheckOut =>
            $"{item.EmployeeName} did not check out on {item.FirstDay?.ToShortText()}.",
        NotificationKeys.OwnMissingCheckOut =>
            $"You did not check out on {item.FirstDay?.ToShortText()}. Please contact Human Resources to correct it.",
        NotificationKeys.ContractEnding =>
            $"{item.EmployeeName}'s contract end date is {item.FirstDay?.ToShortText()}. Please renew the contract or end the service.",
        NotificationKeys.LeaveWaiting =>
            $"{item.EmployeeName} requested leave for {Period(item)}. It is waiting for your decision.",
        NotificationKeys.OwnLeaveApproved => $"Your leave for {Period(item)} has been approved.",
        NotificationKeys.OwnLeaveRejected => $"Your leave request for {Period(item)} has been rejected.",
        NotificationKeys.OwnLeaveHolidayAdded =>
            $"A public holiday was added during your leave for {Period(item)}. It does not count as leave.",
        NotificationKeys.OwnLeaveHolidayDeleted =>
            $"A public holiday during your leave for {Period(item)} was removed. The day counts as leave again.",
        NotificationKeys.OwnLeaveSuspended =>
            $"You were suspended during your leave for {Period(item)}. Those days do not count as leave.",
        _ => throw new InvalidOperationException($"There is no text for the notification '{item.MessageKey}'."),
    };

    private static string Period(NotificationItem item) =>
        item.FirstDay is { } first ? DisplayText.ToPeriodText(first, item.LastDay ?? first) : string.Empty;
}
