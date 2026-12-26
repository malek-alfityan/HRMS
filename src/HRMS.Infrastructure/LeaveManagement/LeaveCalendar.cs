using HRMS.Application.Attendance.Contracts;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

/// <summary>
/// The days that a leave costs: the working days, without the days on which the employee was suspended. A suspension
/// that still lasts is not taken off yet, because nobody knows when it ends.
/// </summary>
internal sealed class LeaveCalendar(HrmsDbContext db, IWorkCalendar calendar)
{
    /// <returns>Empty when <paramref name="to"/> is before <paramref name="from"/>.</returns>
    public async Task<IReadOnlyList<DateOnly>> ListDaysAsync(
        int employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var days = await calendar.ListWorkingDaysAsync(from, to, cancellationToken);
        var suspensions = await db.Suspensions
            .Where(s => s.EmployeeId == employeeId && s.EndedOn != null && s.StartDate <= to && s.EndedOn > from)
            .Select(s => new { s.StartDate, s.EndedOn })
            .ToListAsync(cancellationToken);

        return suspensions.Count == 0
            ? days
            : [.. days.Where(day => !suspensions.Any(s => s.StartDate <= day && s.EndedOn > day))];
    }

    /// <summary>How many days of this leave are between the two days, both included. Never more than the leave has.</summary>
    public async Task<int> CountOverlapAsync(LeaveRequest request, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var first = from > request.StartDate ? from : request.StartDate;
        var last = to < request.EndDate ? to : request.EndDate;
        return Math.Min((await ListDaysAsync(request.EmployeeId, first, last, cancellationToken)).Count, request.WorkingDays);
    }
}
