using HRMS.Application.Common;

namespace HRMS.Application.Notifications;

/// <param name="CreatedAt">Company time.</param>
public sealed record NotificationItem(
    int Id, string MessageKey, string? EmployeeName, DateOnly? FirstDay, DateOnly? LastDay, DateTime CreatedAt, bool IsRead);

/// <summary>The notifications of the signed-in user, and nobody else's.</summary>
public interface IMyNotifications
{
    const int PageSize = 20;

    Task<int> CountUnreadAsync(CancellationToken cancellationToken = default);

    /// <summary>Newest first. A page number past the end gives the last page.</summary>
    Task<PagedList<NotificationItem>> ListAsync(int page, CancellationToken cancellationToken = default);

    /// <returns>False when this user has no such notification.</returns>
    Task<bool> MarkAsReadAsync(int id, CancellationToken cancellationToken = default);

    Task MarkAllAsReadAsync(CancellationToken cancellationToken = default);
}
