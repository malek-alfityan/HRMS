using System.ComponentModel.DataAnnotations;

using HRMS.Application.Attendance;
using HRMS.Domain.Attendance;

namespace HRMS.Web.Models;

public sealed record HolidayListViewModel(int Year, IReadOnlyList<int> Years, IReadOnlyList<HolidayItem> Holidays);

/// <summary>The suggestions of the holiday service. The form sends all of them back, so the service is not asked again after an error.</summary>
public sealed class HolidaySuggestionsViewModel
{
    public int Year { get; set; }

    /// <summary>The month to show, or null for the whole year. Only the page uses it, so the service is not asked again for each month.</summary>
    public int? Month { get; set; }

    public List<HolidaySuggestionViewModel> Holidays { get; set; } = [];

    public IReadOnlyList<SuggestedHoliday> Chosen =>
        [.. Holidays.Where(h => h.IsChosen).Select(h => new SuggestedHoliday(h.Date, h.Name))];
}

public sealed class HolidaySuggestionViewModel
{
    public DateOnly Date { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsEstimated { get; set; }

    public bool IsChosen { get; set; }
}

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
