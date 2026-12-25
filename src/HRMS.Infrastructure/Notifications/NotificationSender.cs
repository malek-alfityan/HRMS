using HRMS.Application.Common;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Notifications;
using HRMS.Infrastructure.Persistence;

namespace HRMS.Infrastructure.Notifications;

internal sealed class NotificationSender(HrmsDbContext db, CompanyClock clock) : INotificationSender
{
    public void Add(NewNotification notification) =>
        db.Notifications.Add(Notification.Create(
            notification.RecipientUserId,
            notification.Type,
            notification.MessageKey,
            clock.UtcNow,
            notification.EmployeeName,
            notification.FirstDay,
            notification.LastDay,
            notification.RelatedEntity,
            notification.RelatedId));
}
