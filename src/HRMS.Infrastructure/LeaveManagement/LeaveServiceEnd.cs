using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>
/// Closes the leave of an employee whose service ends. The page that asks for confirmation and the change itself
/// use the same plan, so they always agree.
/// </summary>
internal sealed class LeaveServiceEnd(HrmsDbContext db, LeaveCalendar calendar) : ILeaveAtServiceEnd
{
    public async Task<LeaveAtServiceEnd> PreviewAsync(
        int employeeId, DateOnly lastWorkingDay, CancellationToken cancellationToken = default)
    {
        var plan = await PlanAsync(employeeId, lastWorkingDay, cancellationToken);

        return new LeaveAtServiceEnd(
            plan.Count(p => p.Request.Status != LeaveRequestStatus.Approved),
            plan.Count(p => p.Request.Status == LeaveRequestStatus.Approved && p is { EndsLater: true, DaysKept: 0 }),
            plan.SingleOrDefault(p => p is { EndsLater: true, DaysKept: > 0 })?.Request.EndDate, // Approved leave never overlaps, so at most one.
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
                await db.ReturnToBalanceAsync(request, step.DaysToReturn, cancellationToken);
            }

            if (!step.EndsLater)
            {
                request.CorrectWorkingDays(step.DaysKept);
            }
            else if (step.DaysKept > 0)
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
        // Days of a suspension that lasts until the end are not used, the same as when the employee returns.
        var suspendedFrom = await db.Suspensions
            .Where(s => s.EmployeeId == employeeId && s.EndedOn == null)
            .Select(s => (DateOnly?)s.StartDate)
            .SingleOrDefaultAsync(cancellationToken);

        var rows = await (
            from request in db.LeaveRequests
            where request.EmployeeId == employeeId
            where LeaveRequestRules.PendingStatuses.Contains(request.Status)
                || (request.Status == LeaveRequestStatus.Approved && (request.EndDate > lastWorkingDay || request.EndDate >= suspendedFrom))
            join type in db.LeaveTypes on request.LeaveTypeId equals type.Id
            select new { Request = request, type.UsesBalance })
            .ToListAsync(cancellationToken);
        var plan = new List<Step>();

        foreach (var row in rows)
        {
            var request = row.Request;
            if (request.Status != LeaveRequestStatus.Approved)
            {
                plan.Add(new Step(request, EndsLater: true, DaysKept: 0, DaysToReturn: 0)); // Nothing was deducted yet.
                continue;
            }

            var endsLater = request.EndDate > lastWorkingDay;
            var daysKept = endsLater
                ? await calendar.CountOverlapAsync(request, request.StartDate, lastWorkingDay, cancellationToken)
                : request.WorkingDays;

            if (suspendedFrom is { } firstDay)
            {
                daysKept = Math.Max(0, daysKept - await calendar.CountOverlapAsync(request, firstDay, lastWorkingDay, cancellationToken));
            }

            if (!endsLater && daysKept == request.WorkingDays)
            {
                continue;
            }

            plan.Add(new Step(request, endsLater, daysKept, row.UsesBalance ? request.WorkingDays - daysKept : 0));
        }

        return plan;
    }

    /// <param name="EndsLater">The request does not end by the last working day, so it is shortened or cancelled.</param>
    private sealed record Step(LeaveRequest Request, bool EndsLater, int DaysKept, int DaysToReturn);
}
