namespace HRMS.Application.Attendance;

public enum DayKind
{
    WorkingDay,
    Weekend,
    PublicHoliday,
}

/// <param name="CheckIn">Company time.</param>
/// <param name="CheckOut">Company time; null while the employee is still checked in.</param>
public sealed record SessionItem(DateTime CheckIn, DateTime? CheckOut, TimeSpan Duration, bool IsLate, bool IsOutsideWorkHours);

/// <param name="IsOnLeave">Approved leave covers today. Checking in stays possible and is never late.</param>
/// <param name="Sessions">In the order of the day.</param>
public sealed record AttendanceDay(
    DayKind Kind, bool IsOnLeave, TimeOnly WorkStart, TimeOnly WorkEnd, IReadOnlyList<SessionItem> Sessions)
{
    public bool IsCheckedIn => Sessions.Any(s => s.CheckOut is null);

    /// <summary>The sessions that are closed; the one in progress is not counted yet.</summary>
    public TimeSpan Worked => Sessions.Aggregate(TimeSpan.Zero, (total, s) => total + s.Duration);
}

/// <summary>
/// The signed-in employee records their own attendance (UC-13, UC-14). The employee and the time come from the
/// server, never from the browser. A broken rule throws DomainException with a message for the user.
/// </summary>
public interface IMyAttendance
{
    /// <returns>Null when the user is not an employee who works now, such as the Admin.</returns>
    Task<AttendanceDay?> FindTodayAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens a session. One left open on an earlier day is marked as missing its check-out, and HR is notified.</summary>
    /// <returns>False when the user is not an employee who works now.</returns>
    Task<bool> CheckInAsync(CancellationToken cancellationToken = default);

    /// <summary>Closes the session opened today.</summary>
    /// <returns>False when the user is not an employee who works now.</returns>
    Task<bool> CheckOutAsync(CancellationToken cancellationToken = default);
}
