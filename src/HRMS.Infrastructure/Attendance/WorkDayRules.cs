using HRMS.Application.Attendance;
using HRMS.Domain.Attendance;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

/// <summary>What the work settings and holidays say about one day. Used when checking in and when correcting.</summary>
internal sealed record WorkDayRules(DateOnly Date, WorkSettings Settings, DayKind Kind)
{
    public static async Task<WorkDayRules> LoadAsync(HrmsDbContext db, DateOnly date, CancellationToken cancellationToken)
    {
        var settings = await db.WorkSettings.AsNoTracking().SingleAsync(cancellationToken);
        var isHoliday = await db.PublicHolidays.AnyAsync(h => h.Date == date, cancellationToken);

        return new WorkDayRules(
            date,
            settings,
            isHoliday ? DayKind.PublicHoliday : settings.IsWeekend(date) ? DayKind.Weekend : DayKind.WorkingDay);
    }

    /// <summary>Only the first check-in of a working day can be late.</summary>
    public bool IsLate(DateTime companyTime, bool isFirstOfDay) =>
        isFirstOfDay && Kind == DayKind.WorkingDay && Settings.IsLate(Minute(companyTime));

    public bool IsOutsideWorkHours(DateTime companyTime) =>
        Settings.IsOutsideWorkHours(Date, Minute(companyTime), Kind == DayKind.PublicHoliday);

    // Without seconds, as on the screen.
    private static TimeOnly Minute(DateTime time) => new(time.Hour, time.Minute);
}
