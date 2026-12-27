namespace HRMS.Application.Attendance;

public sealed record HolidayItem(int Id, DateOnly Date, string NameEn, string? NameAr);

/// <param name="To">The last day; null for a holiday of one day.</param>
public sealed record HolidayInput(DateOnly From, DateOnly? To, string NameEn, string? NameAr);

/// <summary>Public holidays (UC-23). A broken rule throws DomainException with a message for the user.</summary>
public interface IPublicHolidayService
{
    /// <summary>The most days that can be added at once, so a mistyped year does not fill the calendar.</summary>
    public const int MaxDaysAtOnce = 14;

    Task<IReadOnlyList<HolidayItem>> ListAsync(int year, CancellationToken cancellationToken = default);

    /// <summary>The years to choose from: this year, the next one, and every year that has holidays. Newest first.</summary>
    Task<IReadOnlyList<int>> ListYearsAsync(CancellationToken cancellationToken = default);

    /// <returns>Null when there is no such holiday.</returns>
    Task<HolidayItem?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Adds one record for each day. Either all days are added or none.</summary>
    Task AddAsync(HolidayInput input, CancellationToken cancellationToken = default);

    /// <summary>Adds the suggestions that HR chose, and remembers that they came from the service. Either all are added or none.</summary>
    Task AddSuggestedAsync(IReadOnlyList<SuggestedHoliday> chosen, CancellationToken cancellationToken = default);

    /// <returns>False when there is no such holiday.</returns>
    Task<bool> RenameAsync(int id, string nameEn, string? nameAr, CancellationToken cancellationToken = default);

    /// <summary>Removes the record for good (docs/decisions/0001); the audit log keeps what it was.</summary>
    /// <returns>False when there is no such holiday.</returns>
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
}
