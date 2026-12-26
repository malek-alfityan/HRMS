using HRMS.Application.Attendance.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>
/// A holiday inside approved leave is not a day of leave, even when it is added after the approval: the day goes back
/// to the balance. When a holiday added by mistake is deleted, the day is deducted again. Requests that still wait
/// need nothing, because their days are counted again at the final approval.
/// </summary>
internal sealed class LeaveAfterHolidayChange(HrmsDbContext db, LeaveCalendar calendar, LeaveNotifications notifications)
    : IHolidayChangeHandler
{
    public Task HolidaysAddedAsync(IReadOnlyList<DateOnly> days, CancellationToken cancellationToken) =>
        RecountAsync(days, NotificationKeys.OwnLeaveHolidayAdded, cancellationToken);

    public Task HolidayDeletedAsync(DateOnly day, CancellationToken cancellationToken) =>
        RecountAsync([day], NotificationKeys.OwnLeaveHolidayDeleted, cancellationToken);

    private async Task RecountAsync(IReadOnlyList<DateOnly> days, string messageKey, CancellationToken cancellationToken)
    {
        var (first, last) = (days.Min(), days.Max());
        var isAdded = messageKey == NotificationKeys.OwnLeaveHolidayAdded;

        // The record of someone who left is closed.
        var rows = await (
            from request in db.LeaveRequests
            where request.Status == LeaveRequestStatus.Approved && request.StartDate <= last && request.EndDate >= first
            join employee in db.Employees on request.EmployeeId equals employee.Id
            where employee.EmploymentStatus != EmploymentStatus.Terminated
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            select new { Request = request, type.UsesBalance, EmployeeName = employee.FirstNameEn + " " + employee.LastNameEn })
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            var request = row.Request;
            var before = request.WorkingDays;
            var now = (await calendar.ListDaysAsync(request.EmployeeId, request.StartDate, request.EndDate, cancellationToken)).Count;
            var changed = days.Count(day => day >= request.StartDate && day <= request.EndDate);

            // Only these holidays may change the number. Another reason for a difference, such as a new weekend,
            // does not change leave that is already approved.
            var after = isAdded
                ? Math.Max(before - changed, Math.Min(before, now))
                : Math.Min(before + changed, Math.Max(before, now));
            if (after == before)
            {
                continue; // For example the holiday is on a weekend.
            }

            if (row.UsesBalance)
            {
                await ChangeBalanceAsync(request, after - before, row.EmployeeName, cancellationToken);
            }

            request.CorrectWorkingDays(after);
            await notifications.AddDaysChangedAsync(request, messageKey, cancellationToken);
        }
    }

    private async Task ChangeBalanceAsync(LeaveRequest request, int moreDays, string employeeName, CancellationToken cancellationToken)
    {
        if (moreDays < 0)
        {
            await db.ReturnToBalanceAsync(request, -moreDays, cancellationToken);
            return;
        }

        var balance = await db.LeaveBalances.SingleAsync(
            b => b.EmployeeId == request.EmployeeId && b.LeaveTypeId == request.LeaveTypeId && b.Year == request.StartDate.Year,
            cancellationToken);

        if (balance.RemainingDays < moreDays)
        {
            throw new DomainException(UserMessages.HolidayDeleteNeedsBalance(employeeName));
        }

        balance.Deduct(moreDays);
    }
}
