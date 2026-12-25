namespace HRMS.Application.Attendance.Contracts;

/// <summary>
/// Which days the company works. The only place that answers this question, so attendance and leave
/// can never count the days differently.
/// </summary>
public interface IWorkCalendar
{
    /// <summary>The days from <paramref name="from"/> to <paramref name="to"/>, both included, without weekends and public holidays.</summary>
    /// <returns>Empty when <paramref name="to"/> is before <paramref name="from"/>.</returns>
    Task<IReadOnlyList<DateOnly>> ListWorkingDaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}
