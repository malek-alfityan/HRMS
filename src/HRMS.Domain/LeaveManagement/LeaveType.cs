using HRMS.Domain.Common;

namespace HRMS.Domain.LeaveManagement;

/// <summary>
/// A kind of leave such as Annual or Sick, configured by the HR Manager (UC-23).
/// A type that was used is deactivated, never deleted.
/// </summary>
public sealed class LeaveType : AuditableEntity, ISoftDeletable
{
    public const int NameMaxLength = 100;
    public const int MaxDaysPerYear = 365;
    public const int MaxAllowedPastDays = 30;

    /// <summary>Years of service after which <see cref="DaysAfterLongService"/> applies.</summary>
    public const int LongServiceYears = 5;

    /// <summary>During probation a prorated type gives the days of at most this many months.</summary>
    public const int ProbationMonths = 3;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private LeaveType(
        string nameEn,
        string? nameAr,
        bool isPaid,
        bool usesBalance,
        int defaultDaysPerYear,
        bool countsTowardDepartmentLimit,
        int maxPastDays,
        int? daysAfterLongService,
        bool isProrated,
        bool carriesOver)
    {
        NameEn = nameEn;
        NameAr = nameAr;
        IsPaid = isPaid;
        UsesBalance = usesBalance;
        DefaultDaysPerYear = defaultDaysPerYear;
        CountsTowardDepartmentLimit = countsTowardDepartmentLimit;
        MaxPastDays = maxPastDays;
        DaysAfterLongService = daysAfterLongService;
        IsProrated = isProrated;
        CarriesOver = carriesOver;
        IsActive = true;
    }

    public string NameEn { get; private set; }

    public string? NameAr { get; private set; }

    public bool IsPaid { get; private set; }

    /// <summary>Requests of this type are deducted from a yearly balance.</summary>
    public bool UsesBalance { get; private set; }

    /// <summary>The yearly balance of a new employee; 0 when the type has no balance.</summary>
    public int DefaultDaysPerYear { get; private set; }

    /// <summary>The yearly balance from the year in which the employee completes five years; null when it stays the same.</summary>
    public int? DaysAfterLongService { get; private set; }

    /// <summary>A part of the year gives a part of the days: for new employees and during probation.</summary>
    public bool IsProrated { get; private set; }

    /// <summary>Unused days move to the next year, for one year only.</summary>
    public bool CarriesOver { get; private set; }

    /// <summary>Requests of this type count toward the department's maximum leave percent (annual and unpaid).</summary>
    public bool CountsTowardDepartmentLimit { get; private set; }

    /// <summary>How many days in the past a request may start. 0 for most types; 7 for sick leave.</summary>
    public int MaxPastDays { get; private set; }

    public bool IsActive { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTime? DeletedAtUtc { get; private set; }

    public string? DeletedByUserId { get; private set; }

    public static LeaveType Create(
        string nameEn,
        string? nameAr,
        bool isPaid,
        bool usesBalance,
        int defaultDaysPerYear,
        bool countsTowardDepartmentLimit,
        int maxPastDays = 0,
        int? daysAfterLongService = null,
        bool isProrated = false,
        bool carriesOver = false) =>
        new(
            Guard.Required(nameEn, NameMaxLength, "English name"),
            Guard.Optional(nameAr, NameMaxLength, "Arabic name"),
            isPaid,
            usesBalance,
            ValidDays(usesBalance, defaultDaysPerYear),
            countsTowardDepartmentLimit,
            ValidPastDays(maxPastDays),
            ValidDaysAfterLongService(usesBalance, defaultDaysPerYear, daysAfterLongService),
            usesBalance && isProrated,
            usesBalance && carriesOver);

    public void Update(
        string nameEn,
        string? nameAr,
        bool isPaid,
        bool usesBalance,
        int defaultDaysPerYear,
        bool countsTowardDepartmentLimit,
        int maxPastDays,
        int? daysAfterLongService,
        bool isProrated,
        bool carriesOver)
    {
        NameEn = Guard.Required(nameEn, NameMaxLength, "English name");
        NameAr = Guard.Optional(nameAr, NameMaxLength, "Arabic name");
        IsPaid = isPaid;
        UsesBalance = usesBalance;
        DefaultDaysPerYear = ValidDays(usesBalance, defaultDaysPerYear);
        CountsTowardDepartmentLimit = countsTowardDepartmentLimit;
        MaxPastDays = ValidPastDays(maxPastDays);
        DaysAfterLongService = ValidDaysAfterLongService(usesBalance, defaultDaysPerYear, daysAfterLongService);
        IsProrated = usesBalance && isProrated;
        CarriesOver = usesBalance && carriesOver;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    /// <summary>True when a request of this type may start on <paramref name="startDate"/>, seen from <paramref name="today"/>.</summary>
    public bool AllowsStartDate(DateOnly startDate, DateOnly today) => startDate >= today.AddDays(-MaxPastDays);

    /// <summary>The days an employee gets for <paramref name="year"/>, rounded to the nearest half day.</summary>
    public decimal EntitledDays(int year, DateOnly hireDate, bool isOnProbation)
    {
        if (!UsesBalance || hireDate.Year > year)
        {
            return 0;
        }

        var fullYear = DaysAfterLongService is { } more && hireDate.Year + LongServiceYears <= year ? more : DefaultDaysPerYear;

        if (!IsProrated)
        {
            return fullYear;
        }

        // The month of hire counts as a whole month.
        var months = hireDate.Year == year ? 13 - hireDate.Month : 12;

        if (isOnProbation)
        {
            months = Math.Min(months, ProbationMonths);
        }

        return Math.Round(fullYear * months / 12m * 2, MidpointRounding.AwayFromZero) / 2;
    }

    private static int ValidDays(bool usesBalance, int days)
    {
        if (days is < 0 or > MaxDaysPerYear)
        {
            throw new DomainException($"Days per year must be between 0 and {MaxDaysPerYear}.", nameof(DefaultDaysPerYear));
        }

        if (!usesBalance)
        {
            return 0; // There is nothing to deduct from, so a number here would only confuse.
        }

        return days > 0
            ? days
            : throw new DomainException("Please enter the days per year for a type with a balance.", nameof(DefaultDaysPerYear));
    }

    private static int? ValidDaysAfterLongService(bool usesBalance, int daysPerYear, int? days)
    {
        if (!usesBalance || days is null)
        {
            return null;
        }

        return days >= daysPerYear && days <= MaxDaysPerYear
            ? days
            : throw new DomainException(
                $"Please enter a number from the days per year up to {MaxDaysPerYear}, or leave it empty.", nameof(DaysAfterLongService));
    }

    private static int ValidPastDays(int days) =>
        days is >= 0 and <= MaxAllowedPastDays
            ? days
            : throw new DomainException($"Past days must be between 0 and {MaxAllowedPastDays}.", nameof(MaxPastDays));
}
