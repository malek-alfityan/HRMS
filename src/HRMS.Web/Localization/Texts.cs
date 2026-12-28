using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;

namespace HRMS.Web.Localization;

/// <summary>
/// The words of the site in the language of the user. The English text is the key, and Texts.ar.resx holds the Arabic.
/// A text without a translation is shown in English; ArabicTextTests finds it.
/// </summary>
public static partial class Texts
{
    private static readonly ResourceManager Resources = new(typeof(Texts));

    // The sentences with a place for a value, such as "{0} is required.", from the longest to the shortest.
    private static readonly Lazy<(Regex Pattern, string Key)[]> Patterns = new(() =>
        [.. Arabic()!.Cast<DictionaryEntry>()
            .Select(entry => (string)entry.Key)
            .Where(key => key.Contains("{0}") && key.EndsWith('.')) // Only whole sentences: "{0} {1}" fits everything.
            .OrderByDescending(key => key.Length)
            .Select(key => (new Regex($"^{Place().Replace(Regex.Escape(key), "(.+)")}$"), key))]);

    /// <summary>The text in the language of the user, with its values in place of {0}, {1}.</summary>
    public static string T(string english, params object?[] values)
    {
        var text = Find(english) ?? english;
        return values.Length == 0 ? text : string.Format(CultureInfo.InvariantCulture, text, values);
    }

    /// <summary>A number with its word, for example "1 employee" and "4 employees".</summary>
    public static string Count(int number, string one, string many) => T(number == 1 ? one : many, number);

    /// <summary>
    /// A message that arrives complete, with its values already inside: those of the Domain and the Application,
    /// which know nothing about languages.
    /// </summary>
    public static string Translate(string message)
    {
        if (!Languages.IsArabic || Find(message) is not null)
        {
            return T(message);
        }

        foreach (var (pattern, key) in Patterns.Value)
        {
            if (pattern.Match(message) is { Success: true } match)
            {
                return T(key, [.. match.Groups.Values.Skip(1).Select(group => (object)T(group.Value))]);
            }
        }

        return message;
    }

    // A resource file does not tell "Late" from "late", and Arabic has no capital letters.
    private static string? Find(string english) => Languages.IsArabic ? Arabic()?.GetString(english, ignoreCase: true) : null;

    private static ResourceSet? Arabic() =>
        Resources.GetResourceSet(CultureInfo.GetCultureInfo(Languages.Arabic), createIfNotExists: true, tryParents: false);

    [GeneratedRegex(@"\\\{\d}")]
    private static partial Regex Place();
}
