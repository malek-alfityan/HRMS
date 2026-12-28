using System.Globalization;
using System.Text.RegularExpressions;

using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;

using static HRMS.Web.Localization.Texts;

namespace HRMS.Web.Models;

/// <summary>How values are written on the pages, in one place.</summary>
public static partial class DisplayText
{
    /// <summary>FullTime becomes "Full time".</summary>
    public static string ToText(this Enum value) => ToWords(value.ToString());

    public static string ToText(this LeaveRequestStatus status) => status switch
    {
        LeaveRequestStatus.PendingManager => T("Waiting for manager"),
        LeaveRequestStatus.PendingHr => T("Waiting for HR"),
        _ => ToWords(status.ToString()),
    };

    /// <summary>The same for a name that is already text.</summary>
    public static string ToWords(string name) =>
        T(WordStart().Replace(name, match => $" {match.Value.ToLowerInvariant()}"));

    /// <summary>The role as shown to users, for example "HR Manager".</summary>
    public static string ToRoleText(string role) => T(Roles.DisplayName(role));

    /// <summary>In numbers, so it is the same in both languages: 02/09/2024 is 2 September.</summary>
    public static string ToText(this DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>With the day of the week, for example Monday, 02/09/2024.</summary>
    public static string ToDayText(DateOnly date) => T("{0}, {1}", date.DayOfWeek.ToText(), date.ToText());

    /// <summary>For example 10/01/2027 to 12/01/2027.</summary>
    public static string ToPeriodText(DateOnly first, DateOnly last) =>
        first == last ? first.ToText() : T("{0} to {1}", first.ToText(), last.ToText());

    /// <summary>The name of a month, from 1 for January.</summary>
    public static string ToMonthText(int month) => T(CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month));

    /// <summary>What the employee can still request in a year, under the leave type.</summary>
    public static string ToBalanceText(this LeaveChoice choice, int year) =>
        !choice.UsesBalance
            ? T("This type has no yearly balance.")
            : choice.Years.FirstOrDefault(y => y.Year == year) switch
            {
                null => string.Empty,
                { AvailableDays: null } => T("Your balance for {0} is not available yet.", year),
                { PendingDays: > 0 } y =>
                    T("{0} days available in {1}, after {2} in pending requests.", y.AvailableDays.Value.ToDaysText(), year, y.PendingDays),
                { } y => T("{0} days available in {1}.", y.AvailableDays.Value.ToDaysText(), year),
            };

    /// <summary>For example 24/12/2026, 10:15.</summary>
    public static string ToText(this DateTime time) =>
        T("{0}, {1}", DateOnly.FromDateTime(time).ToText(), time.ToTimeText());

    /// <summary>Only the time, for example 08:05.</summary>
    public static string ToTimeText(this DateTime time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string ToText(this TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>For example 8 h 05 min.</summary>
    public static string ToText(this TimeSpan duration) =>
        T("{0:#,##0} h {1:00} min", (int)duration.TotalHours, duration.Minutes);

    /// <summary>Leave days without needless zeros, for example 14 or 3.5.</summary>
    public static string ToDaysText(this decimal days) => days.ToString("0.##", CultureInfo.InvariantCulture);

    [GeneratedRegex("(?<!^)[A-Z]")]
    private static partial Regex WordStart();
}
