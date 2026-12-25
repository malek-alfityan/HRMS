using System.ComponentModel.DataAnnotations;

using HRMS.Application.Attendance;
using HRMS.Domain.Attendance;

namespace HRMS.Web.Models;

public sealed record HolidayListViewModel(int Year, IReadOnlyList<int> Years, IReadOnlyList<HolidayItem> Holidays);

/// <summary>The edit form. The date cannot be changed: a wrong one is deleted and added again.</summary>
public class HolidayNameViewModel
{
    [Display(Name = "English name")]
    [Required(ErrorMessage = "Please enter the English name.")]
    [StringLength(PublicHoliday.NameMaxLength, ErrorMessage = "The English name must be {1} characters or fewer.")]
    public string NameEn { get; set; } = string.Empty;

    [Display(Name = "Arabic name")]
    [StringLength(PublicHoliday.NameMaxLength, ErrorMessage = "The Arabic name must be {1} characters or fewer.")]
    public string? NameAr { get; set; }
}

public sealed class HolidayCreateViewModel : HolidayNameViewModel
{
    [Display(Name = "First day")]
    [Required(ErrorMessage = "Please enter the first day.")]
    public DateOnly? From { get; set; }

    [Display(Name = "Last day")]
    public DateOnly? To { get; set; }

    public HolidayInput ToInput() => new(From!.Value, To, NameEn, NameAr);
}
