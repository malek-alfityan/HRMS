using HRMS.Domain.Common;

namespace HRMS.Domain.Attendance;

/// <summary>
/// One check-in and check-out. A work day can have several sessions; worked hours are their sum.
/// Times are UTC; WorkDate is the day in the company time zone.
/// Application checks that sessions of the same day do not overlap.
/// </summary>
public sealed class AttendanceSession : AuditableEntity
{
    public const int CorrectionReasonMaxLength = 500;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private AttendanceSession(
        int employeeId,
        DateOnly workDate,
        DateTime checkInUtc,
        AttendanceStatus status,
        AttendanceSource source,
        bool isLate,
        bool isOutsideWorkHours)
    {
        EmployeeId = employeeId;
        WorkDate = workDate;
        CheckInUtc = checkInUtc;
        Status = status;
        Source = source;
        IsLate = isLate;
        IsOutsideWorkHours = isOutsideWorkHours;
    }

    public int EmployeeId { get; private set; }

    public DateOnly WorkDate { get; private set; }

    public DateTime CheckInUtc { get; private set; }

    public DateTime? CheckOutUtc { get; private set; }

    public AttendanceStatus Status { get; private set; }

    public AttendanceSource Source { get; private set; }

    /// <summary>
    /// The first check-in of a working day came after the late limit. Kept with the session, so a later change
    /// of the work settings does not change days that have passed.
    /// </summary>
    public bool IsLate { get; private set; }

    /// <summary>On a weekend or holiday, or started well before work hours, so a manager can review it.</summary>
    public bool IsOutsideWorkHours { get; private set; }

    /// <summary>Why HR entered or fixed the times. Required for every correction.</summary>
    public string? CorrectionReason { get; private set; }

    /// <summary>The employee checks in (UC-13). The time comes from the server clock, never the browser.</summary>
    public static AttendanceSession CheckIn(int employeeId, DateOnly workDate, DateTime checkInUtc, bool isLate, bool isOutsideWorkHours) =>
        new(
            Guard.ValidId(employeeId, "Employee"),
            workDate,
            EnsureUtc(checkInUtc),
            AttendanceStatus.Open,
            AttendanceSource.Employee,
            isLate,
            isOutsideWorkHours);

    /// <summary>HR adds a session the employee forgot (UC-16).</summary>
    public static AttendanceSession AddByHr(
        int employeeId,
        DateOnly workDate,
        DateTime checkInUtc,
        DateTime checkOutUtc,
        string reason,
        bool isLate,
        bool isOutsideWorkHours)
    {
        var session = new AttendanceSession(
            Guard.ValidId(employeeId, "Employee"),
            workDate,
            EnsureUtc(checkInUtc),
            AttendanceStatus.Corrected,
            AttendanceSource.HR,
            isLate,
            isOutsideWorkHours);

        session.Correct(checkInUtc, checkOutUtc, reason);

        return session;
    }

    /// <summary>The employee checks out (UC-14).</summary>
    public void CheckOut(DateTime checkOutUtc)
    {
        if (Status != AttendanceStatus.Open)
        {
            throw new DomainException("Only an open session can be checked out.");
        }

        CheckOutUtc = ValidCheckOut(CheckInUtc, checkOutUtc);
        Status = AttendanceStatus.Complete;
    }

    /// <summary>Flags a session that stayed open after its work day (UC-15).</summary>
    public void MarkMissingCheckOut()
    {
        if (Status != AttendanceStatus.Open)
        {
            throw new DomainException("Only an open session can be marked as missing a check-out.");
        }

        Status = AttendanceStatus.MissingCheckOut;
    }

    /// <summary>HR fixes the times (UC-16). The old and new values go to the audit log.</summary>
    public void Correct(DateTime checkInUtc, DateTime checkOutUtc, string reason)
    {
        var checkIn = EnsureUtc(checkInUtc);

        CheckOutUtc = ValidCheckOut(checkIn, checkOutUtc);
        CheckInUtc = checkIn;
        CorrectionReason = Guard.Required(reason, CorrectionReasonMaxLength, "Correction reason");
        Status = AttendanceStatus.Corrected;
    }

    /// <summary>
    /// Sets the two flags again after a correction. An earlier session of the day can also change them:
    /// only the first check-in of a day can be late.
    /// </summary>
    public void Review(bool isLate, bool isOutsideWorkHours)
    {
        IsLate = isLate;
        IsOutsideWorkHours = isOutsideWorkHours;
    }

    /// <summary>
    /// True when the two share time. Ending at the minute the other starts is allowed. Without a check-out:
    /// an open session goes on, and for a missing check-out only the check-in is known.
    /// </summary>
    public bool Overlaps(DateTime checkInUtc, DateTime checkOutUtc)
    {
        var start = WithoutSeconds(CheckInUtc);

        if (CheckOutUtc is { } end)
        {
            return start < checkOutUtc && checkInUtc < WithoutSeconds(end);
        }

        return start < checkOutUtc && (Status == AttendanceStatus.Open || checkInUtc <= start);
    }

    /// <summary>
    /// Length of a closed session; zero while it is still open. Seconds are left out of both times,
    /// so it always equals the difference between the times on the screen.
    /// </summary>
    public TimeSpan Duration => CheckOutUtc is null ? TimeSpan.Zero : WithoutSeconds(CheckOutUtc.Value) - WithoutSeconds(CheckInUtc);

    private static DateTime WithoutSeconds(DateTime time) => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMinute));

    private static DateTime ValidCheckOut(DateTime checkInUtc, DateTime checkOutUtc) =>
        EnsureUtc(checkOutUtc) > checkInUtc
            ? checkOutUtc
            : throw new DomainException("Check-out must be after check-in.");

    private static DateTime EnsureUtc(DateTime value) =>
        Guard.Utc(value, "Attendance time");
}
