using HRMS.Application.Attendance;
using HRMS.Domain.Attendance;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

/// <summary>
/// What the work settings, the holidays and the approved leave say about one day of one employee.
/// Used when checking in and when correcting.
/// </summary>
internal sealed record WorkDayRules(DateOnly Date, WorkSettings Settings, DayKind Kind, bool IsOnLeave)
{
    public static async Task<WorkDayRules> LoadAsync(
        HrmsDbContext db, int employeeId, DateOnly date, CancellationToken cancellationToken)
    {
        var settings = await db.WorkSettings.AsNoTracking().SingleAsync(cancellationToken);
        var isHoliday = await db.PublicHolidays.AnyAsync(h => h.Date == date, cancellationToken);
        var isOnLeave = await db.LeaveRequests.AnyAsync(
            r => r.EmployeeId == employeeId && r.Status == LeaveRequestStatus.Approved && r.StartDate <= date && r.EndDate >= date,
            cancellationToken);

        return new WorkDayRules(
            date,
            settings,
            isHoliday ? DayKind.PublicHoliday : settings.IsWeekend(date) ? DayKind.Weekend : DayKind.WorkingDay,
            isOnLeave);
    }

    /// <summary>Only the first check-in of a working day can be late, and never on a day of approved leave.</summary>
    public bool IsLate(DateTime companyTime, bool isFirstOfDay) =>
        isFirstOfDay && Kind == DayKind.WorkingDay && !IsOnLeave && Settings.IsLate(Minute(companyTime));

    public bool IsOutsideWorkHours(DateTime companyTime) =>
        Settings.IsOutsideWorkHours(Date, Minute(companyTime), Kind == DayKind.PublicHoliday);

    // Without seconds, as on the screen.
    private static TimeOnly Minute(DateTime time) => new(time.Hour, time.Minute);
}
