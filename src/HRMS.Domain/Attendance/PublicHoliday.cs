using HRMS.Domain.Common;

namespace HRMS.Domain.Attendance;

/// <summary>
/// An official holiday. Holidays are not counted as leave days.
/// A wrong holiday is deleted for real (the delete is audited); see docs/decisions/0001-deletion-policy.md.
/// </summary>
public sealed class PublicHoliday : AuditableEntity
{
    public const int NameMaxLength = 100;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private PublicHoliday(DateOnly date, string nameEn, string? nameAr, HolidaySource source)
    {
        Date = date;
        NameEn = nameEn;
        NameAr = nameAr;
        Source = source;
    }

    /// <summary>Unique: one holiday per date.</summary>
    public DateOnly Date { get; private set; }

    public string NameEn { get; private set; }

    public string? NameAr { get; private set; }

    public HolidaySource Source { get; private set; }

    public static PublicHoliday Create(DateOnly date, string nameEn, string? nameAr = null, HolidaySource source = HolidaySource.Manual) =>
        new(
            date,
            Guard.Required(nameEn, NameMaxLength, "English name"),
            Guard.Optional(nameAr, NameMaxLength, "Arabic name"),
            Enum.IsDefined(source) ? source : throw new DomainException("Holiday source is not valid."));

    public void Rename(string nameEn, string? nameAr)
    {
        NameEn = Guard.Required(nameEn, NameMaxLength, "English name");
        NameAr = Guard.Optional(nameAr, NameMaxLength, "Arabic name");
    }
}
