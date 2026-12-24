using System.ComponentModel.DataAnnotations;

using HRMS.Application.Organization;
using HRMS.Domain.Organization;

namespace HRMS.Web.Models;

public sealed record DepartmentListViewModel(IReadOnlyList<DepartmentListItem> Departments, string? Search, bool? IsActive);

/// <summary>The add and edit forms. Manager and status are used only when editing.</summary>
public sealed class DepartmentFormViewModel
{
    [Display(Name = "Code")]
    [Required(ErrorMessage = "Please enter the department code.")]
    [StringLength(Department.CodeMaxLength, ErrorMessage = "The code must be {1} characters or fewer.")]
    public string Code { get; set; } = string.Empty;

    [Display(Name = "English name")]
    [Required(ErrorMessage = "Please enter the English name.")]
    [StringLength(Department.NameMaxLength, ErrorMessage = "The English name must be {1} characters or fewer.")]
    public string NameEn { get; set; } = string.Empty;

    [Display(Name = "Arabic name")]
    [StringLength(Department.NameMaxLength, ErrorMessage = "The Arabic name must be {1} characters or fewer.")]
    public string? NameAr { get; set; }

    [Display(Name = "Description")]
    [StringLength(Department.DescriptionMaxLength, ErrorMessage = "The description must be {1} characters or fewer.")]
    public string? Description { get; set; }

    [Display(Name = "Maximum on leave (%)")]
    [Required(ErrorMessage = "Please enter the maximum percentage on leave.")]
    [Range(1, 100, ErrorMessage = "The percentage must be between {1} and {2}.")]
    public int? MaxLeavePercent { get; set; } = Department.DefaultMaxLeavePercent;

    [Display(Name = "Manager")]
    public int? ManagerEmployeeId { get; set; }

    [Display(Name = "Status")]
    public bool IsActive { get; set; } = true;

    public DepartmentInput ToInput() => new(Code, NameEn, NameAr, Description, MaxLeavePercent!.Value);

    public static DepartmentFormViewModel From(DepartmentDetails department) => new()
    {
        Code = department.Code,
        NameEn = department.NameEn,
        NameAr = department.NameAr,
        Description = department.Description,
        MaxLeavePercent = department.MaxLeavePercent,
        ManagerEmployeeId = department.ManagerEmployeeId,
        IsActive = department.IsActive,
    };
}
