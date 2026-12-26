using System.Globalization;
using System.Text.RegularExpressions;

using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;

namespace HRMS.Web.Models;

/// <summary>How values are written on the pages, in one place.</summary>
public static partial class DisplayText
{
    /// <summary>FullTime becomes "Full time".</summary>
    public static string ToText(this Enum value) => ToWords(value.ToString());

    public static string ToText(this LeaveRequestStatus status) => status switch
    {
        LeaveRequestStatus.PendingManager => "Waiting for manager",
        LeaveRequestStatus.PendingHr => "Waiting for HR",
        _ => ToWords(status.ToString()),
    };

    /// <summary>The same for a name that is already text.</summary>
    public static string ToWords(string name) =>
        WordStart().Replace(name, match => $" {match.Value.ToLowerInvariant()}");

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

    /// <summary>What the employee can still request in a year, under the leave type.</summary>
    public static string ToBalanceText(this LeaveChoice choice, int year) =>
        !choice.UsesBalance
            ? "This type has no yearly balance."
            : choice.Years.FirstOrDefault(y => y.Year == year) switch
            {
                null => string.Empty,
                { AvailableDays: null } => $"Your balance for {year} is not available yet.",
                { PendingDays: > 0 } y =>
                    $"{y.AvailableDays.Value.ToDaysText()} days available in {year}, after {y.PendingDays} in pending requests.",
                { } y => $"{y.AvailableDays.Value.ToDaysText()} days available in {year}.",
            };

    /// <summary>For example 24 Dec 2026, 10:15.</summary>
    public static string ToText(this DateTime time) => time.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Only the time, for example 08:05.</summary>
    public static string ToTimeText(this DateTime time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string ToText(this TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>For example 8 h 05 min.</summary>
    public static string ToText(this TimeSpan duration) => string.Create(CultureInfo.InvariantCulture, $"{(int)duration.TotalHours:#,##0} h {duration.Minutes:00} min");

    /// <summary>Leave days without needless zeros, for example 14 or 3.5.</summary>
    public static string ToDaysText(this decimal days) => days.ToString("0.##", CultureInfo.InvariantCulture);

    [GeneratedRegex("(?<!^)[A-Z]")]
    private static partial Regex WordStart();
}
