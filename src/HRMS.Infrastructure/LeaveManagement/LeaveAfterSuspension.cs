using HRMS.Application.Employees.Contracts;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>
/// Someone who is suspended does not use their approved leave, so the days go back to the balance when they return.
/// When the service ends instead, <see cref="LeaveServiceEnd"/> does it.
/// </summary>
internal sealed class LeaveAfterSuspension(HrmsDbContext db, LeaveCalendar calendar, LeaveNotifications notifications)
    : IEmployeeChangeHandler
{
    public async Task BeforeSaveAsync(EmployeeChange change, CancellationToken cancellationToken)
    {
        if (change.Kind != EmployeeChangeKind.Activated)
        {
            return;
        }

        // Still open in the database, but the change already gave this object its end. None means the end of a probation.
        var suspension = await db.Suspensions.SingleOrDefaultAsync(
            s => s.EmployeeId == change.EmployeeId && s.EndedOn == null, cancellationToken);
        if (suspension?.EndedOn is not { } firstDayBack)
        {
            return;
        }

        var lastDay = firstDayBack.AddDays(-1);
        var rows = await (
            from request in db.LeaveRequests
            where request.EmployeeId == change.EmployeeId
                && request.Status == LeaveRequestStatus.Approved
                && request.StartDate <= lastDay && request.EndDate >= suspension.StartDate
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            select new { Request = request, type.UsesBalance })
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            var request = row.Request;
            var suspendedDays = await calendar.CountOverlapAsync(request, suspension.StartDate, lastDay, cancellationToken);
            if (suspendedDays == 0)
            {
                continue; // For example only the weekend.
            }

            if (row.UsesBalance)
            {
                await db.ReturnToBalanceAsync(request, suspendedDays, cancellationToken);
            }

            request.CorrectWorkingDays(request.WorkingDays - suspendedDays);
            await notifications.AddDaysChangedAsync(request, NotificationKeys.OwnLeaveSuspended, cancellationToken);
        }
    }

    public Task AfterSaveAsync(EmployeeChange change, CancellationToken cancellationToken) => Task.CompletedTask;
}
