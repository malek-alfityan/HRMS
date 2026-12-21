using HRMS.Domain.Common;

namespace HRMS.Domain.Organization;

/// <summary>
/// A job title such as Accountant. It belongs to the whole company and may be linked to one department (FR-04).
/// </summary>
public sealed class Position : AuditableEntity, ISoftDeletable
{
    public const int CodeMaxLength = 20;
    public const int TitleMaxLength = 100;
    public const int DescriptionMaxLength = 500;
    public const int GradeMaxLength = 20;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private Position(string code, string titleEn, string? titleAr, string? description, string? grade, int? departmentId)
    {
        Code = code;
        TitleEn = titleEn;
        TitleAr = titleAr;
        Description = description;
        Grade = grade;
        DepartmentId = departmentId;
        IsActive = true;
    }

    public string Code { get; private set; }

    public string TitleEn { get; private set; }

    public string? TitleAr { get; private set; }

    public string? Description { get; private set; }

    /// <summary>Level or grade, for example "G3" or "Senior".</summary>
    public string? Grade { get; private set; }

    /// <summary>Optional: set only when the title exists in a single department.</summary>
    public int? DepartmentId { get; private set; }

    public bool IsActive { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTime? DeletedAtUtc { get; private set; }

    public string? DeletedByUserId { get; private set; }

    public static Position Create(
        string code,
        string titleEn,
        string? titleAr = null,
        string? description = null,
        string? grade = null,
        int? departmentId = null) =>
        new(
            NormalizeCode(code),
            Guard.Required(titleEn, TitleMaxLength, "English title"),
            Guard.Optional(titleAr, TitleMaxLength, "Arabic title"),
            Guard.Optional(description, DescriptionMaxLength, "Description"),
            Guard.Optional(grade, GradeMaxLength, "Grade"),
            ValidDepartmentId(departmentId));

    public void UpdateDetails(string code, string titleEn, string? titleAr, string? description, string? grade, int? departmentId)
    {
        Code = NormalizeCode(code);
        TitleEn = Guard.Required(titleEn, TitleMaxLength, "English title");
        TitleAr = Guard.Optional(titleAr, TitleMaxLength, "Arabic title");
        Description = Guard.Optional(description, DescriptionMaxLength, "Description");
        Grade = Guard.Optional(grade, GradeMaxLength, "Grade");
        DepartmentId = ValidDepartmentId(departmentId);
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    private static string NormalizeCode(string code) =>
        Guard.Required(code, CodeMaxLength, "Code").ToUpperInvariant();

    private static int? ValidDepartmentId(int? departmentId) =>
        departmentId is null ? null : Guard.ValidId(departmentId.Value, "Department");
}
