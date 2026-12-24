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

    [GeneratedRegex("(?<!^)[A-Z]")]
    private static partial Regex WordStart();
}
