using HRMS.Application.Common;
using HRMS.Application.Notifications;
using HRMS.Domain.Notifications;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Notifications;

internal sealed class MyNotifications(HrmsDbContext db, ICurrentUser currentUser, CompanyClock clock) : IMyNotifications
{
    public async Task<NotificationOverview> GetOverviewAsync(CancellationToken cancellationToken = default) =>
        new(
            await Mine().CountAsync(n => !n.IsRead, cancellationToken),
            await ReadAsync(0, IMyNotifications.LatestCount, cancellationToken));

    public async Task<PagedList<NotificationItem>> ListAsync(int page, CancellationToken cancellationToken = default)
    {
        const int pageSize = IMyNotifications.PageSize;
        var totalCount = await Mine().CountAsync(cancellationToken);
        var validPage = Math.Clamp(page, 1, PagedList<NotificationItem>.PageCountFor(totalCount, pageSize));

        return new PagedList<NotificationItem>(
            await ReadAsync((validPage - 1) * pageSize, pageSize, cancellationToken), totalCount, validPage, pageSize);
    }

    public async Task<bool> MarkAsReadAsync(int id, CancellationToken cancellationToken = default)
    {
        var notification = await Mine().SingleOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (notification is null)
        {
            return false;
        }

        notification.MarkAsRead(clock.UtcNow);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task MarkAllAsReadAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;

        return Mine()
            .Where(n => !n.IsRead)
            .ExecuteUpdateAsync(
                set => set.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAtUtc, now), cancellationToken);
    }

    private async Task<IReadOnlyList<NotificationItem>> ReadAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var rows = await Mine()
            .AsNoTracking()
            .OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(n => new NotificationItem(
                n.Id, n.MessageKey, n.EmployeeName, n.FirstDay, n.LastDay, clock.ToCompanyTime(n.CreatedAtUtc), n.IsRead)),
        ];
    }

    // Every query starts here, so a user can never reach someone else's notifications by changing an id.
    private IQueryable<Notification> Mine() => db.Notifications.Where(n => n.RecipientUserId == currentUser.UserId);
}
