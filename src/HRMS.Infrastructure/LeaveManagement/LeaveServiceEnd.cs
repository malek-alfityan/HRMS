using HRMS.Application.Attendance.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>
/// Closes the leave of an employee whose service ends. The page that asks for confirmation and the change itself
/// use the same plan, so they always agree.
/// </summary>
internal sealed class LeaveServiceEnd(HrmsDbContext db, IWorkCalendar calendar) : ILeaveAtServiceEnd
{
    public async Task<LeaveAtServiceEnd> PreviewAsync(
        int employeeId, DateOnly lastWorkingDay, CancellationToken cancellationToken = default)
    {
        var plan = await PlanAsync(employeeId, lastWorkingDay, cancellationToken);

        return new LeaveAtServiceEnd(
            plan.Count(p => p.Request.Status != LeaveRequestStatus.Approved),
            plan.Count(p => p.Request.Status == LeaveRequestStatus.Approved && p.DaysKept == 0),
            plan.SingleOrDefault(p => p.DaysKept > 0)?.Request.EndDate, // Approved leave never overlaps, so at most one.
            plan.Sum(p => p.DaysToReturn));
    }

    /// <summary>Changes the tracked records; the caller saves them.</summary>
    public async Task ApplyAsync(int employeeId, DateOnly lastWorkingDay, CancellationToken cancellationToken)
    {
        foreach (var step in await PlanAsync(employeeId, lastWorkingDay, cancellationToken))
        {
            var request = step.Request;

            if (step.DaysToReturn > 0)
            {
                var balance = await db.LeaveBalances.SingleAsync(
                    b => b.EmployeeId == employeeId && b.LeaveTypeId == request.LeaveTypeId && b.Year == request.StartDate.Year,
                    cancellationToken);
                balance.Return(step.DaysToReturn);
            }

            if (step.DaysKept > 0)
            {
                request.Shorten(lastWorkingDay, step.DaysKept);
            }
            else
            {
                request.CancelBecauseServiceEnded();
            }
        }
    }

    private async Task<List<Step>> PlanAsync(int employeeId, DateOnly lastWorkingDay, CancellationToken cancellationToken)
    {
        var rows = await (
            from request in db.LeaveRequests
            where request.EmployeeId == employeeId
            where LeaveRequestRules.PendingStatuses.Contains(request.Status)
                || (request.Status == LeaveRequestStatus.Approved && request.EndDate > lastWorkingDay)
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            select new { Request = request, type.UsesBalance })
            .ToListAsync(cancellationToken);
        var plan = new List<Step>();

        foreach (var row in rows)
        {
            var request = row.Request;
            if (request.Status != LeaveRequestStatus.Approved)
            {
                plan.Add(new Step(request, DaysKept: 0, DaysToReturn: 0)); // Nothing was deducted yet.
                continue;
            }

            var daysKept = request.StartDate > lastWorkingDay
                ? 0
                : (await calendar.ListWorkingDaysAsync(request.StartDate, lastWorkingDay, cancellationToken)).Count;

            // A holiday that was removed after the approval must not make the leave longer than it was.
            daysKept = Math.Min(daysKept, request.WorkingDays);
            plan.Add(new Step(request, daysKept, row.UsesBalance ? request.WorkingDays - daysKept : 0));
        }

        return plan;
    }

    private sealed record Step(LeaveRequest Request, int DaysKept, int DaysToReturn);
}
