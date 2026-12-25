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
        _ => throw new InvalidOperationException($"There is no text for the notification '{item.MessageKey}'."),
    };
}
