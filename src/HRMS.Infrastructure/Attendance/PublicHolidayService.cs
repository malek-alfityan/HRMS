using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Domain.Attendance;
using HRMS.Domain.Common;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

internal sealed class PublicHolidayService(HrmsDbContext db, CompanyClock clock) : IPublicHolidayService
{
    public async Task<IReadOnlyList<HolidayItem>> ListAsync(int year, CancellationToken cancellationToken = default) =>
        await db.PublicHolidays
            .Where(h => h.Date.Year == year)
            .OrderBy(h => h.Date)
            .Select(h => new HolidayItem(h.Id, h.Date, h.NameEn, h.NameAr))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> ListYearsAsync(CancellationToken cancellationToken = default)
    {
        var used = await db.PublicHolidays.Select(h => h.Date.Year).Distinct().ToListAsync(cancellationToken);
        var thisYear = clock.Today.Year;

        return [.. used.Union([thisYear, thisYear + 1]).OrderDescending()];
    }

    public Task<HolidayItem?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        db.PublicHolidays
            .Where(h => h.Id == id)
            .Select(h => new HolidayItem(h.Id, h.Date, h.NameEn, h.NameAr))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task AddAsync(HolidayInput input, CancellationToken cancellationToken = default)
    {
        var from = input.From;
        var to = input.To ?? from;
        EnsurePeriodIsValid(from, to);

        // The unique index is the real guarantee; this check gives a clearer message next to the field.
        if (await db.PublicHolidays.AnyAsync(h => h.Date >= from && h.Date <= to, cancellationToken))
        {
            throw new DomainException(UserMessages.HolidayDateInUse, nameof(HolidayInput.From));
        }

        for (var date = from; date <= to; date = date.AddDays(1))
        {
            db.PublicHolidays.Add(PublicHoliday.Create(date, input.NameEn, input.NameAr));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RenameAsync(int id, string nameEn, string? nameAr, CancellationToken cancellationToken = default)
    {
        var holiday = await db.PublicHolidays.SingleOrDefaultAsync(h => h.Id == id, cancellationToken);
        if (holiday is null)
        {
            return false;
        }

        holiday.Rename(nameEn, nameAr);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var holiday = await db.PublicHolidays.SingleOrDefaultAsync(h => h.Id == id, cancellationToken);
        if (holiday is null)
        {
            return false;
        }

        db.PublicHolidays.Remove(holiday);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private void EnsurePeriodIsValid(DateOnly from, DateOnly to)
    {
        var thisYear = clock.Today.Year;
        if (from.Year < thisYear - 1 || from.Year > thisYear + 2)
        {
            throw new DomainException(UserMessages.HolidayDateNotValid, nameof(HolidayInput.From));
        }

        if (to < from)
        {
            throw new DomainException(UserMessages.HolidayEndBeforeStart, nameof(HolidayInput.To));
        }

        if (to.DayNumber - from.DayNumber >= IPublicHolidayService.MaxDaysAtOnce)
        {
            throw new DomainException(UserMessages.HolidayTooLong, nameof(HolidayInput.To));
        }
    }
}
