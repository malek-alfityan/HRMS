using HRMS.Application.Notifications;
using HRMS.Application.Notifications.Contracts;

using static HRMS.Web.Localization.Texts;

namespace HRMS.Web.Models;

/// <summary>The words of each notification, in one place.</summary>
public static class NotificationText
{
    public static string For(NotificationItem item) => item.MessageKey switch
    {
        NotificationKeys.MissingCheckOut =>
            T("{0} did not check out on {1}.", item.EmployeeName, item.FirstDay?.ToText()),
        NotificationKeys.OwnMissingCheckOut =>
            T("You did not check out on {0}. Please contact Human Resources to correct it.", item.FirstDay?.ToText()),
        NotificationKeys.ContractEnding =>
            T("{0}'s contract end date is {1}. Please renew the contract or end the service.", item.EmployeeName, item.FirstDay?.ToText()),
        NotificationKeys.LeaveWaiting =>
            T("{0} requested leave for {1}. It is waiting for your decision.", item.EmployeeName, Period(item)),
        NotificationKeys.OwnLeaveApproved => T("Your leave for {0} has been approved.", Period(item)),
        NotificationKeys.OwnLeaveRejected => T("Your leave request for {0} has been rejected.", Period(item)),
        NotificationKeys.OwnLeaveHolidayAdded =>
            T("A public holiday was added during your leave for {0}. It does not count as leave.", Period(item)),
        NotificationKeys.OwnLeaveHolidayDeleted =>
            T("A public holiday during your leave for {0} was removed. The day counts as leave again.", Period(item)),
        NotificationKeys.OwnLeaveSuspended =>
            T("You were suspended during your leave for {0}. Those days do not count as leave.", Period(item)),
        _ => throw new InvalidOperationException($"There is no text for the notification '{item.MessageKey}'."),
    };

    private static string Period(NotificationItem item) =>
        item.FirstDay is { } first ? DisplayText.ToPeriodText(first, item.LastDay ?? first) : string.Empty;
}
