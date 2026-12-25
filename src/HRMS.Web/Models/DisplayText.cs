using System.Globalization;
using System.Text.RegularExpressions;

using HRMS.Application.LeaveManagement;

namespace HRMS.Web.Models;

/// <summary>How values are written on the pages, in one place.</summary>
public static partial class DisplayText
{
    /// <summary>FullTime becomes "Full time".</summary>
    public static string ToText(this Enum value) =>
        WordStart().Replace(value.ToString(), match => $" {match.Value.ToLowerInvariant()}");

    /// <summary>For example 2 September 2024.</summary>
    public static string ToText(this DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>For tables, for example 2 Sep 2024.</summary>
    public static string ToShortText(this DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>A period without repeating the month or the year, for example 10 to 12 Jan 2027.</summary>
    public static string ToPeriodText(DateOnly first, DateOnly last)
    {
        if (first == last)
        {
            return first.ToShortText();
        }

        var format = first.Year != last.Year ? "d MMM yyyy" : first.Month != last.Month ? "d MMM" : "%d";
        return $"{first.ToString(format, CultureInfo.InvariantCulture)} to {last.ToShortText()}";
    }

    /// <summary>What the employee can still request, under the leave type.</summary>
    public static string ToBalanceText(this LeaveChoice choice) => choice switch
    {
        { UsesBalance: false } => "This type has no yearly balance.",
        { AvailableDays: null } => "Your balance for this year is not available yet.",
        { PendingDays: > 0 } =>
            $"{choice.AvailableDays.Value.ToDaysText()} days available this year, after {choice.PendingDays} in pending requests.",
        _ => $"{choice.AvailableDays.Value.ToDaysText()} days available this year.",
    };

    /// <summary>For example 24 Dec 2026, 10:15.</summary>
    public static string ToText(this DateTime time) => time.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Only the time, for example 08:05.</summary>
    public static string ToTimeText(this DateTime time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string ToText(this TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>For example 8 h 05 min.</summary>
    public static string ToText(this TimeSpan duration) => $"{(int)duration.TotalHours} h {duration.Minutes:00} min";

    /// <summary>Leave days without needless zeros, for example 14 or 3.5.</summary>
    public static string ToDaysText(this decimal days) => days.ToString("0.##", CultureInfo.InvariantCulture);

    [GeneratedRegex("(?<!^)[A-Z]")]
    private static partial Regex WordStart();
}
