using HRMS.Application.Common;

namespace HRMS.Application.Notifications;

/// <param name="CreatedAt">Company time.</param>
public sealed record NotificationItem(
    int Id, string MessageKey, string? EmployeeName, DateOnly? FirstDay, DateOnly? LastDay, DateTime CreatedAt, bool IsRead);

/// <summary>The record a notification is about, for example "AttendanceSession" and its id.</summary>
/// <param name="MessageKey">Tells whether it is for the employee or for the person who decides.</param>
public sealed record NotificationTarget(string? Entity, int? Id, string MessageKey);

/// <param name="Latest">Newest first, read ones included.</param>
public sealed record NotificationOverview(int UnreadCount, IReadOnlyList<NotificationItem> Latest);

/// <summary>The notifications of the signed-in user, and nobody else's.</summary>
public interface IMyNotifications
{
    const int PageSize = 20;
    const int LatestCount = 5;

    /// <summary>What the bell shows.</summary>
    Task<NotificationOverview> GetOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>Newest first. A page number past the end gives the last page.</summary>
    Task<PagedList<NotificationItem>> ListAsync(int page, CancellationToken cancellationToken = default);

    /// <summary>Marks the notification as read.</summary>
    /// <returns>What it is about, or null when this user has no such notification.</returns>
    Task<NotificationTarget?> OpenAsync(int id, CancellationToken cancellationToken = default);
}
