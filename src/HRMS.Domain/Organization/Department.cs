using HRMS.Domain.Common;

namespace HRMS.Domain.Organization;

/// <summary>
/// A department such as Finance or HR. It has at most one manager (FR-03).
/// </summary>
public sealed class Department : AuditableEntity, ISoftDeletable
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;
    public const int DefaultMaxLeavePercent = 20;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private Department(string code, string nameEn, string? nameAr, string? description, int maxLeavePercent)
    {
        Code = code;
        NameEn = nameEn;
        NameAr = nameAr;
        Description = description;
        MaxLeavePercent = maxLeavePercent;
        IsActive = true;
    }

    public string Code { get; private set; }

    public string NameEn { get; private set; }

    public string? NameAr { get; private set; }

    public string? Description { get; private set; }

    /// <summary>
    /// The employee who manages this department. Only the id is kept, because Employees is another module.
    /// Application checks that the manager works in this department.
    /// </summary>
    public int? ManagerEmployeeId { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>The highest share of this department that may be on leave on the same day.</summary>
    public int MaxLeavePercent { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTime? DeletedAtUtc { get; private set; }

    public string? DeletedByUserId { get; private set; }

    public static Department Create(
        string code,
        string nameEn,
        string? nameAr = null,
        string? description = null,
        int maxLeavePercent = DefaultMaxLeavePercent) =>
        new(
            NormalizeCode(code),
            Guard.Required(nameEn, NameMaxLength, "English name"),
            Guard.Optional(nameAr, NameMaxLength, "Arabic name"),
            Guard.Optional(description, DescriptionMaxLength, "Description"),
            ValidLeavePercent(maxLeavePercent));

    public void UpdateDetails(string code, string nameEn, string? nameAr, string? description, int maxLeavePercent)
    {
        Code = NormalizeCode(code);
        NameEn = Guard.Required(nameEn, NameMaxLength, "English name");
        NameAr = Guard.Optional(nameAr, NameMaxLength, "Arabic name");
        Description = Guard.Optional(description, DescriptionMaxLength, "Description");
        MaxLeavePercent = ValidLeavePercent(maxLeavePercent);
    }

    /// <summary>How many people may be on leave on the same day. Rounded up, so a small department can always send one person.</summary>
    public int MaxPeopleOnLeave(int employeeCount) =>
        Math.Max(1, (int)Math.Ceiling(employeeCount * MaxLeavePercent / 100m));

    public void AssignManager(int employeeId) =>
        ManagerEmployeeId = Guard.ValidId(employeeId, "Manager");

    public void RemoveManager() => ManagerEmployeeId = null;

    public void Activate() => IsActive = true;

    /// <summary>Application checks first that no active employee is still in the department (UC-06).</summary>
    public void Deactivate() => IsActive = false;

    private static string NormalizeCode(string code) =>
        Guard.Required(code, CodeMaxLength, "Code").ToUpperInvariant();

    private static int ValidLeavePercent(int percent) =>
        percent is >= 1 and <= 100
            ? percent
            : throw new DomainException("Maximum leave percent must be between 1 and 100.");
}
