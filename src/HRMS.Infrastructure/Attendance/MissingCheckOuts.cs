using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Notifications;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

/// <summary>Sessions that stayed open after their day (UC-15): marks them and notifies the people who can act.</summary>
internal sealed class MissingCheckOuts(
    HrmsDbContext db,
    IEmployeeSummaries employees,
    IUserDirectory users,
    INotificationSender notifications,
    CompanyClock clock)
{
    /// <summary>Marks one session. The caller saves, so the mark and the notifications are saved together.</summary>
    public async Task MarkAsync(AttendanceSession session, CancellationToken cancellationToken)
    {
        session.MarkMissingCheckOut();

        var employee = await employees.GetContactsAsync(session.EmployeeId, cancellationToken);
        var others = new HashSet<string>(await users.ListUserIdsWithAsync(Permissions.CorrectAttendance, cancellationToken));
        if (employee.ManagerUserId is not null)
        {
            others.Add(employee.ManagerUserId);
        }

        if (employee.UserId is not null)
        {
            others.Remove(employee.UserId); // An HR user who forgot gets only the message about themselves.
            Notify(employee.UserId, NotificationKeys.OwnMissingCheckOut, employeeName: null);
        }

        foreach (var userId in others)
        {
            Notify(userId, NotificationKeys.MissingCheckOut, employee.Name);
        }

        void Notify(string userId, string messageKey, string? employeeName) =>
            notifications.Add(new NewNotification(
                userId,
                NotificationType.MissingCheckOut,
                messageKey,
                employeeName,
                session.WorkDate,
                RelatedEntity: nameof(AttendanceSession),
                RelatedId: session.Id));
    }

    /// <summary>Marks every session left open on an earlier day.</summary>
    /// <returns>How many were marked.</returns>
    public async Task<int> MarkAllAsync(CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var ids = await db.AttendanceSessions
            .Where(s => s.Status == AttendanceStatus.Open && s.WorkDate < today)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
        var count = 0;

        // Saved one by one, so a problem with one session does not hold back the others.
        foreach (var id in ids)
        {
            var session = await db.AttendanceSessions
                .SingleOrDefaultAsync(s => s.Id == id && s.Status == AttendanceStatus.Open, cancellationToken);
            if (session is null)
            {
                continue;
            }

            try
            {
                await MarkAsync(session, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                count++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // The employee checked in, or HR corrected the session, at the same moment. It is no longer open.
            }

            db.ChangeTracker.Clear();
        }

        return count;
    }
}
