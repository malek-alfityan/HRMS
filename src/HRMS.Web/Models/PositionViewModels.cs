using System.ComponentModel.DataAnnotations;

using HRMS.Application.Organization;
using HRMS.Domain.Organization;

namespace HRMS.Web.Models;

public sealed record PositionListViewModel(
    IReadOnlyList<PositionListItem> Positions,
    IReadOnlyList<DepartmentOption> Departments,
    string? Search,
    int? DepartmentId,
    bool? IsActive);

/// <summary>The add and edit forms. Status is used only when editing.</summary>
public sealed class PositionFormViewModel
{
    [Display(Name = "Code")]
    [Required(ErrorMessage = "Please enter the position code.")]
    [StringLength(Position.CodeMaxLength, ErrorMessage = "The code must be {1} characters or fewer.")]
    public string Code { get; set; } = string.Empty;

    [Display(Name = "Grade")]
    [StringLength(Position.GradeMaxLength, ErrorMessage = "The grade must be {1} characters or fewer.")]
    public string? Grade { get; set; }

    [Display(Name = "English title")]
    [Required(ErrorMessage = "Please enter the English title.")]
    [StringLength(Position.TitleMaxLength, ErrorMessage = "The English title must be {1} characters or fewer.")]
    public string TitleEn { get; set; } = string.Empty;

    [Display(Name = "Arabic title")]
    [StringLength(Position.TitleMaxLength, ErrorMessage = "The Arabic title must be {1} characters or fewer.")]
    public string? TitleAr { get; set; }

    [Display(Name = "Department")]
    public int? DepartmentId { get; set; }

    [Display(Name = "Description")]
    [StringLength(Position.DescriptionMaxLength, ErrorMessage = "The description must be {1} characters or fewer.")]
    public string? Description { get; set; }

    [Display(Name = "Status")]
    public bool IsActive { get; set; } = true;

    public PositionInput ToInput() => new(Code, TitleEn, TitleAr, Description, Grade, DepartmentId);

    public static PositionFormViewModel From(PositionDetails position) => new()
    {
        Code = position.Code,
        Grade = position.Grade,
        TitleEn = position.TitleEn,
        TitleAr = position.TitleAr,
        DepartmentId = position.DepartmentId,
        Description = position.Description,
        IsActive = position.IsActive,
    };
}
