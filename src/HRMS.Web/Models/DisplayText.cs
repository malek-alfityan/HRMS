using System.Globalization;
using System.Text.RegularExpressions;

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
