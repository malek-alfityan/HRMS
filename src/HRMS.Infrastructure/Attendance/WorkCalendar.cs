using HRMS.Application.Attendance.Contracts;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

internal sealed class WorkCalendar(HrmsDbContext db) : IWorkCalendar
{
    public async Task<IReadOnlyList<DateOnly>> ListWorkingDaysAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        if (to < from)
        {
            return [];
        }

        var settings = await db.WorkSettings.AsNoTracking().SingleAsync(cancellationToken);
        var holidays = await db.PublicHolidays
            .Where(h => h.Date >= from && h.Date <= to)
            .Select(h => h.Date)
            .ToHashSetAsync(cancellationToken);

        return
        [
            .. Enumerable.Range(0, to.DayNumber - from.DayNumber + 1)
                .Select(from.AddDays)
                .Where(day => !settings.IsWeekend(day) && !holidays.Contains(day)),
        ];
    }
}
