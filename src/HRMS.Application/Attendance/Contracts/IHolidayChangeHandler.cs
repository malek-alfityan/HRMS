namespace HRMS.Application.Attendance.Contracts;

/// <summary>
/// What another module must do when public holidays are added or deleted. The module implements this, so Attendance
/// does not need to know Leave. It runs inside the transaction of the change, after the holidays are saved,
/// and the caller saves again after it.
/// </summary>
public interface IHolidayChangeHandler
{
    Task HolidaysAddedAsync(IReadOnlyList<DateOnly> days, CancellationToken cancellationToken);

    /// <exception cref="Domain.Common.DomainException">The holiday must stay, with a message for the user.</exception>
    Task HolidayDeletedAsync(DateOnly day, CancellationToken cancellationToken);
}
