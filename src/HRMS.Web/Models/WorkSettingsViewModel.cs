using System.ComponentModel.DataAnnotations;

using HRMS.Application.Attendance;
using HRMS.Domain.Attendance;

namespace HRMS.Web.Models;

public sealed class WorkSettingsViewModel
{
    /// <summary>The check boxes, in the order of the week.</summary>
    public static readonly IReadOnlyList<WeekDays> Week =
        [.. Enum.GetValues<WeekDays>().Where(day => day is not (WeekDays.None or WeekDays.All))];

    [Display(Name = "Work starts at")]
    [Required(ErrorMessage = "Please enter the start of the work day.")]
    public TimeOnly? WorkStart { get; set; }

    [Display(Name = "Work ends at")]
    [Required(ErrorMessage = "Please enter the end of the work day.")]
    public TimeOnly? WorkEnd { get; set; }

    [Display(Name = "Late after (minutes)")]
    [Required(ErrorMessage = "Please enter the number of minutes.")]
    [Range(0, WorkSettings.MaxLateGraceMinutes, ErrorMessage = "The minutes must be between {1} and {2}.")]
    public int? LateGraceMinutes { get; set; }

    [Display(Name = "Early arrival (minutes)")]
    [Required(ErrorMessage = "Please enter the number of minutes.")]
    [Range(0, WorkSettings.MaxEarlyArrivalMinutes, ErrorMessage = "The minutes must be between {1} and {2}.")]
    public int? EarlyArrivalMinutes { get; set; }

    [Display(Name = "Weekend")]
    public List<WeekDays> WeekendDays { get; set; } = [];

    public byte[] RowVersion { get; set; } = [];

    public WorkSettingsInput ToInput() => new(
        WorkStart!.Value,
        WorkEnd!.Value,
        LateGraceMinutes!.Value,
        EarlyArrivalMinutes!.Value,
        WeekendDays.Aggregate(WeekDays.None, (days, day) => days | day));

    public static WorkSettingsViewModel From(WorkSettingsDetails settings) => new()
    {
        WorkStart = settings.Values.WorkStart,
        WorkEnd = settings.Values.WorkEnd,
        LateGraceMinutes = settings.Values.LateGraceMinutes,
        EarlyArrivalMinutes = settings.Values.EarlyArrivalMinutes,
        WeekendDays = [.. Week.Where(day => settings.Values.WeekendDays.HasFlag(day))],
        RowVersion = settings.RowVersion,
    };
}
