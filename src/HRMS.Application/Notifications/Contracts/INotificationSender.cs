using HRMS.Domain.Notifications;

namespace HRMS.Application.Notifications.Contracts;

/// <param name="MessageKey">One of NotificationKeys.</param>
/// <param name="EmployeeName">The employee the text mentions.</param>
/// <param name="RelatedEntity">The record it is about, for example "AttendanceSession".</param>
public sealed record NewNotification(
    string RecipientUserId,
    NotificationType Type,
    string MessageKey,
    string? EmployeeName = null,
    DateOnly? FirstDay = null,
    DateOnly? LastDay = null,
    string? RelatedEntity = null,
    int? RelatedId = null);

/// <summary>How the other modules notify a user inside the system.</summary>
public interface INotificationSender
{
    /// <summary>
    /// Adds the notification to the changes of the running use case. It is saved together with them, so nobody is
    /// notified of something that was not saved.
    /// </summary>
    void Add(NewNotification notification);
}
