namespace HRMS.Application.Attendance;

/// <param name="Name">English, as the service writes it.</param>
/// <param name="IsEstimated">True when the date can still change, such as a religious holiday before the announcement.</param>
public sealed record SuggestedHoliday(DateOnly Date, string Name, bool IsEstimated = false);

/// <summary>
/// Official holidays from an external service (docs/decisions/0005). They are only suggestions: nothing is saved here,
/// and HR adds the right ones through <see cref="IPublicHolidayService"/> with its rules.
/// </summary>
public interface IHolidaySuggestions
{
    /// <summary>By date, one for each date. Throws DomainException with a message for the user when the service cannot be used now.</summary>
    Task<IReadOnlyList<SuggestedHoliday>> ListAsync(int year, CancellationToken cancellationToken = default);
}
