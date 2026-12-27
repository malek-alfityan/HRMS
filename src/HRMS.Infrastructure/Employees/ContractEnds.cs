using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Notifications;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

/// <summary>Contracts that end soon: notifies the HR users who can renew them or end the service.</summary>
internal sealed class ContractEnds(HrmsDbContext db, IUserDirectory users, INotificationSender notifications, CompanyClock clock)
{
    public const int NoticeDays = 30;

    /// <summary>
    /// One notification for each end date, so a renewed contract gets a new one before its new date. A date that is
    /// closer than 30 days, or already over, is found too: the site may have been off, or HR entered the date late.
    /// </summary>
    /// <returns>For how many contracts someone was notified.</returns>
    public async Task<int> NotifyAllAsync(CancellationToken cancellationToken)
    {
        var lastDay = clock.Today.AddDays(NoticeDays);
        var ending = await db.Employees
            .Where(e => e.EmploymentStatus != EmploymentStatus.Terminated && e.ContractEndDate <= lastDay)
            .Where(e => !db.Notifications.Any(n =>
                n.MessageKey == NotificationKeys.ContractEnding && n.RelatedId == e.Id && n.FirstDay == e.ContractEndDate))
            .Select(e => new { e.Id, Name = e.FirstNameEn + " " + e.LastNameEn, e.ContractEndDate, e.IdentityUserId })
            .ToListAsync(cancellationToken);

        if (ending.Count == 0)
        {
            return 0;
        }

        var hrUsers = await users.ListUserIdsWithAsync(Permissions.EditEmployees, cancellationToken);
        var count = 0;

        foreach (var employee in ending)
        {
            // Nobody renews their own contract, so the notification goes to the other HR users.
            var recipients = hrUsers.Where(userId => userId != employee.IdentityUserId).ToList();

            foreach (var userId in recipients)
            {
                notifications.Add(new NewNotification(
                    userId,
                    NotificationType.ContractEnding,
                    NotificationKeys.ContractEnding,
                    employee.Name,
                    employee.ContractEndDate,
                    RelatedEntity: nameof(Employee),
                    RelatedId: employee.Id));
            }

            if (recipients.Count > 0)
            {
                count++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return count;
    }
}
