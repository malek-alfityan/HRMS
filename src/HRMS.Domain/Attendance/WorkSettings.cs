using HRMS.Domain.Common;

namespace HRMS.Domain.Attendance;

/// <summary>
/// Company work hours and weekend (a single row that the Admin edits, UC-24).
/// The time zone stays in configuration (Hrms:TimeZoneId), because it belongs to the deployment.
/// </summary>
public sealed class WorkSettings : AuditableEntity
{
    public const int MaxLateGraceMinutes = 120;
    public const int MaxEarlyArrivalMinutes = 240;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private WorkSettings(TimeOnly workStart, TimeOnly workEnd, int lateGraceMinutes, int earlyArrivalMinutes, WeekDays weekendDays)
    {
        WorkStart = workStart;
        WorkEnd = workEnd;
        LateGraceMinutes = lateGraceMinutes;
        EarlyArrivalMinutes = earlyArrivalMinutes;
        WeekendDays = weekendDays;
    }

    public TimeOnly WorkStart { get; private set; }

    public TimeOnly WorkEnd { get; private set; }

    /// <summary>A check-in up to this many minutes after WorkStart is not late.</summary>
    public int LateGraceMinutes { get; private set; }

    /// <summary>A check-in more than this many minutes before WorkStart is outside work hours.</summary>
    public int EarlyArrivalMinutes { get; private set; }

    public WeekDays WeekendDays { get; private set; }

    /// <summary>The agreed defaults: 08:00 to 17:00, 15 minutes grace, 15 minutes early, Friday and Saturday off.</summary>
    public static WorkSettings CreateDefault() =>
        new(new TimeOnly(8, 0), new TimeOnly(17, 0), 15, 15, WeekDays.Friday | WeekDays.Saturday);

    public void Update(TimeOnly workStart, TimeOnly workEnd, int lateGraceMinutes, int earlyArrivalMinutes, WeekDays weekendDays)
    {
        if (workEnd <= workStart)
        {
            throw new DomainException("The end of the work day must be after its start.", nameof(WorkEnd));
        }

        if (lateGraceMinutes is < 0 or > MaxLateGraceMinutes)
        {
            throw new DomainException($"Late grace must be between 0 and {MaxLateGraceMinutes} minutes.", nameof(LateGraceMinutes));
        }

        if (earlyArrivalMinutes is < 0 or > MaxEarlyArrivalMinutes)
        {
            throw new DomainException($"Early arrival must be between 0 and {MaxEarlyArrivalMinutes} minutes.", nameof(EarlyArrivalMinutes));
        }

        if ((weekendDays & ~WeekDays.All) != 0 || weekendDays == WeekDays.All)
        {
            throw new DomainException("Please leave at least one working day in the week.", nameof(WeekendDays));
        }

        WorkStart = workStart;
        WorkEnd = workEnd;
        LateGraceMinutes = lateGraceMinutes;
        EarlyArrivalMinutes = earlyArrivalMinutes;
        WeekendDays = weekendDays;
    }

    public bool IsWeekend(DateOnly date) => (WeekendDays & ToWeekDay(date.DayOfWeek)) != 0;

    // TimeSpan instead of TimeOnly.AddMinutes, so the limit never wraps around midnight.
    public bool IsLate(TimeOnly localCheckIn) =>
        localCheckIn.ToTimeSpan() > WorkStart.ToTimeSpan() + TimeSpan.FromMinutes(LateGraceMinutes);

    /// <summary>
    /// True on a weekend or public holiday, or when the check-in is more than EarlyArrivalMinutes before WorkStart.
    /// </summary>
    public bool IsOutsideWorkHours(DateOnly workDate, TimeOnly localCheckIn, bool isPublicHoliday) =>
        isPublicHoliday
        || IsWeekend(workDate)
        || localCheckIn.ToTimeSpan() < WorkStart.ToTimeSpan() - TimeSpan.FromMinutes(EarlyArrivalMinutes);

    private static WeekDays ToWeekDay(DayOfWeek day) => (WeekDays)(1 << (int)day);
}
