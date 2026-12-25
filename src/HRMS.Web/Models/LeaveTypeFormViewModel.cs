using System.ComponentModel.DataAnnotations;

using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;

namespace HRMS.Web.Models;

/// <summary>The add and edit forms. Status and RowVersion are used only when editing.</summary>
public sealed class LeaveTypeFormViewModel
{
    [Display(Name = "English name")]
    [Required(ErrorMessage = "Please enter the English name.")]
    [StringLength(LeaveType.NameMaxLength, ErrorMessage = "The English name must be {1} characters or fewer.")]
    public string NameEn { get; set; } = string.Empty;

    [Display(Name = "Arabic name")]
    [StringLength(LeaveType.NameMaxLength, ErrorMessage = "The Arabic name must be {1} characters or fewer.")]
    public string? NameAr { get; set; }

    [Display(Name = "Paid leave")]
    public bool IsPaid { get; set; } = true;

    [Display(Name = "Deducted from a yearly balance")]
    public bool UsesBalance { get; set; } = true;

    [Display(Name = "Counts toward the department limit")]
    public bool CountsTowardDepartmentLimit { get; set; }

    [Display(Name = "Days per year")]
    [Range(0, LeaveType.MaxDaysPerYear, ErrorMessage = "Please enter a number between {1} and {2}.")]
    public int? DefaultDaysPerYear { get; set; }

    [Display(Name = "Days per year after 5 years")]
    [Range(0, LeaveType.MaxDaysPerYear, ErrorMessage = "Please enter a number between {1} and {2}.")]
    public int? DaysAfterLongService { get; set; }

    [Display(Name = "Calculated by months")]
    public bool IsProrated { get; set; }

    [Display(Name = "Unused days move to the next year")]
    public bool CarriesOver { get; set; }

    [Display(Name = "Days in the past")]
    [Required(ErrorMessage = "Please enter the number of days.")]
    [Range(0, LeaveType.MaxAllowedPastDays, ErrorMessage = "Please enter a number between {1} and {2}.")]
    public int? MaxPastDays { get; set; } = 0;

    [Display(Name = "Status")]
    public bool IsActive { get; set; } = true;

    public byte[] RowVersion { get; set; } = [];

    public LeaveTypeInput ToInput() =>
        new(NameEn, NameAr, IsPaid, UsesBalance, DefaultDaysPerYear ?? 0, CountsTowardDepartmentLimit, MaxPastDays!.Value,
            DaysAfterLongService, IsProrated, CarriesOver);

    public static LeaveTypeFormViewModel From(LeaveTypeDetails type) => new()
    {
        NameEn = type.Input.NameEn,
        NameAr = type.Input.NameAr,
        IsPaid = type.Input.IsPaid,
        UsesBalance = type.Input.UsesBalance,
        CountsTowardDepartmentLimit = type.Input.CountsTowardDepartmentLimit,
        DefaultDaysPerYear = type.Input.UsesBalance ? type.Input.DefaultDaysPerYear : null,
        MaxPastDays = type.Input.MaxPastDays,
        DaysAfterLongService = type.Input.DaysAfterLongService,
        IsProrated = type.Input.IsProrated,
        CarriesOver = type.Input.CarriesOver,
        IsActive = type.IsActive,
        RowVersion = type.RowVersion,
    };
}
