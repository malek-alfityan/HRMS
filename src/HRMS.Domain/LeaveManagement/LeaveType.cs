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

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private LeaveType(
        string nameEn,
        string? nameAr,
        bool isPaid,
        bool usesBalance,
        int defaultDaysPerYear,
        bool countsTowardDepartmentLimit,
        int maxPastDays)
    {
        NameEn = nameEn;
        NameAr = nameAr;
        IsPaid = isPaid;
        UsesBalance = usesBalance;
        DefaultDaysPerYear = defaultDaysPerYear;
        CountsTowardDepartmentLimit = countsTowardDepartmentLimit;
        MaxPastDays = maxPastDays;
        IsActive = true;
    }

    public string NameEn { get; private set; }

    public string? NameAr { get; private set; }

    public bool IsPaid { get; private set; }

    /// <summary>Requests of this type are deducted from a yearly balance.</summary>
    public bool UsesBalance { get; private set; }

    /// <summary>The yearly balance of a new employee; 0 when the type has no balance.</summary>
    public int DefaultDaysPerYear { get; private set; }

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
        int maxPastDays = 0) =>
        new(
            Guard.Required(nameEn, NameMaxLength, "English name"),
            Guard.Optional(nameAr, NameMaxLength, "Arabic name"),
            isPaid,
            usesBalance,
            ValidDays(usesBalance, defaultDaysPerYear),
            countsTowardDepartmentLimit,
            ValidPastDays(maxPastDays));

    public void Update(
        string nameEn,
        string? nameAr,
        bool isPaid,
        bool usesBalance,
        int defaultDaysPerYear,
        bool countsTowardDepartmentLimit,
        int maxPastDays)
    {
        NameEn = Guard.Required(nameEn, NameMaxLength, "English name");
        NameAr = Guard.Optional(nameAr, NameMaxLength, "Arabic name");
        IsPaid = isPaid;
        UsesBalance = usesBalance;
        DefaultDaysPerYear = ValidDays(usesBalance, defaultDaysPerYear);
        CountsTowardDepartmentLimit = countsTowardDepartmentLimit;
        MaxPastDays = ValidPastDays(maxPastDays);
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    /// <summary>True when a request of this type may start on <paramref name="startDate"/>, seen from <paramref name="today"/>.</summary>
    public bool AllowsStartDate(DateOnly startDate, DateOnly today) => startDate >= today.AddDays(-MaxPastDays);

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

    private static int ValidPastDays(int days) =>
        days is >= 0 and <= MaxAllowedPastDays
            ? days
            : throw new DomainException($"Past days must be between 0 and {MaxAllowedPastDays}.", nameof(MaxPastDays));
}
