using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Domain.Audit;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Web.Localization;
using HRMS.Web.Models;

namespace HRMS.IntegrationTests.Web;

/// <summary>Finds the texts that were added in English and forgotten in Texts.ar.resx.</summary>
public sealed partial class ArabicTextTests : IDisposable
{
    private static readonly HashSet<string> Translated = new(
        ReadArabic().Select(text => text.Key), StringComparer.OrdinalIgnoreCase);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public ArabicTextTests() => CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");

    public void Dispose() => CultureInfo.CurrentUICulture = _before;

    [Fact]
    public void EveryTextOfThePages_IsTranslated()
    {
        var texts = Directory.EnumerateFiles(Path.Combine(SourceFolder(), "HRMS.Web"), "*.*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".cs" or ".cshtml" && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(file => TextsIn(File.ReadAllText(file)))
            .ToList();

        Assert.True(texts.Count > 1000); // Otherwise the search itself is broken.
        AssertTranslated(texts);
    }

    [Fact]
    public void EveryFieldAndItsRules_AreTranslated() => AssertTranslated(
        typeof(Texts).Assembly.GetTypes()
            .SelectMany(type => type.GetProperties())
            .SelectMany(property => property.GetCustomAttributes())
            .Select(attribute => attribute switch
            {
                DisplayAttribute display => display.Name,
                ValidationAttribute rule => rule.ErrorMessage,
                _ => null,
            })
            .OfType<string>());

    [Fact]
    public void EveryMessageOfTheApplicationAndTheDomain_IsTranslated()
    {
        var messages = typeof(UserMessages).GetFields().Select(field => (string)field.GetValue(null)!);

        // The Domain writes its messages where they are thrown, so they are read from the code.
        var rules = Directory.EnumerateFiles(Path.Combine(SourceFolder(), "HRMS.Domain"), "*.cs", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .Where(code => code.Contains(nameof(DomainException)))
            .SelectMany(code => SentencePattern().Matches(code).Select(match => match.Groups[1].Value))
            .Where(rule => !rule.EndsWith("in UTC.")) // For developers.
            .Select(rule =>
            {
                var place = 0;
                return PlacePattern().Replace(rule, _ => $"{{{place++}}}");
            })
            .ToList();

        Assert.True(rules.Count > 50);
        AssertTranslated([.. messages, .. rules]);
    }

    [Fact]
    public void EveryStatusTypeAndRole_IsTranslated()
    {
        var values = new[] { typeof(Employee).Assembly, typeof(UserMessages).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsEnum && ShownOnPages(type.Name))
            .SelectMany(type => Enum.GetValues(type).Cast<Enum>())
            .Where(value => value.ToString() is not ("All" or "None"));

        Assert.All(values, value => AssertArabic(value.ToText()));
        Assert.All(Enum.GetValues<LeaveRequestStatus>(), status => AssertArabic(status.ToText())); // It has words of its own.
        Assert.All(Roles.All, role => AssertArabic(DisplayText.ToRoleText(role)));
        Assert.All(Enum.GetValues<DayOfWeek>(), day => AssertArabic(day.ToText()));
        Assert.All(Enumerable.Range(1, 12), month => AssertArabic(DisplayText.ToMonthText(month)));
    }

    /// <summary>The audit log makes its titles and its fields from the names in the code, so they are not written anywhere.</summary>
    [Fact]
    public void EveryRecordAndFieldOfTheAuditLog_IsTranslated()
    {
        var records = typeof(Employee).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(AuditableEntity)) && !type.IsAbstract)
            .ToList();
        Assert.NotEmpty(records);
        string[] notLogged =
            ["Id", "CreatedAtUtc", "CreatedByUserId", "UpdatedAtUtc", "UpdatedByUserId", "IsDeleted", "DeletedAtUtc", "DeletedByUserId"];

        foreach (var record in records)
        {
            Assert.All(["Created", "Updated", "Deleted"], (string action) =>
            {
                var entry = Entry(record.Name, action);
                AssertArabic(AuditText.Title(entry));
                AssertArabic(AuditText.Sentence(entry));
            });

            var fields = record.GetProperties()
                .Where(property => !notLogged.Contains(property.Name) && IsStored(property.PropertyType))
                .Where(property => property.SetMethod is not null);
            Assert.All(fields, field => AssertArabic(AuditText.Field(Entry(record.Name, "Updated"), field.Name)));
        }

        AssertArabic(AuditText.Title(Entry("Report", "Exported")));
    }

    [Theory]
    [InlineData("Work email is required.", "حقل \"بريد العمل\" مطلوب.")] // The name of the field too.
    [InlineData("Please select a valid department.", "يرجى اختيار قيمة صحيحة لحقل \"القسم\".")]
    [InlineData("3 public holidays have been added.", "عدد العطل الرسمية التي أضيفت: 3.")]
    [InlineData("A text that nobody translated.", "A text that nobody translated.")]
    public void CompleteMessage_IsFoundWithItsValues(string english, string arabic) =>
        Assert.Equal(arabic, Texts.Translate(english));

    [Fact]
    public void EveryTranslation_HasAValueAndKnownPlaces() => Assert.All(ReadArabic(), text =>
    {
        Assert.False(string.IsNullOrWhiteSpace(text.Value));
        Assert.Subset(PlacesOf(text.Key), PlacesOf(text.Value));
    });

    [Fact]
    public void English_StaysAsWritten()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

        Assert.Equal("4 employees", Texts.Count(4, "{0} employee", "{0} employees"));
        Assert.Equal("Work email is required.", Texts.Translate("Work email is required."));
    }

    // The first argument of T(...) and the two texts of Count(...), also when it is a choice between texts.
    private static IEnumerable<string> TextsIn(string code)
    {
        foreach (Match call in CallPattern().Matches(code))
        {
            var isCount = call.Groups[1].Value == "Count";
            var depth = 1;
            var argument = 0;

            for (var i = call.Index + call.Length; i < code.Length && depth > 0; i++)
            {
                switch (code[i])
                {
                    case '"':
                        var end = i + 1;
                        while (code[end] != '"')
                        {
                            end += code[end] == '\\' ? 2 : 1;
                        }

                        if (code[i - 1] != '$' && (isCount ? argument is 1 or 2 : argument == 0))
                        {
                            yield return Regex.Unescape(code[(i + 1)..end]);
                        }

                        i = end;
                        break;
                    case '(' or '[' or '{':
                        depth++;
                        break;
                    case ')' or ']' or '}':
                        depth--;
                        break;
                    case ',' when depth == 1:
                        argument++;
                        break;
                }
            }
        }
    }

    private static void AssertTranslated(IEnumerable<string> texts) =>
        Assert.Equal([], texts.Distinct().Where(text => !Translated.Contains(text)));

    private static void AssertArabic(string text)
    {
        // "Rana" and "Sami" are the names in the entries of this test.
        Assert.DoesNotMatch("[A-Za-z]{2}", text.Replace("Rana", "").Replace("Sami", "").Replace("API", ""));
    }

    private static bool ShownOnPages(string name) =>
        name is "AttendanceSource" or "AttendanceStatus" or "LeaveApprovalStage" or "LeaveDecision" or "HolidaySource"
            or "EmploymentStatus" or "TerminationReason" or "EmploymentChangeReason" or "EmploymentType"
            or "AccountStatusFilter" or "AttendanceFilter" or "EmployeeStatusFilter" or "LeaveReportStatus" or "AuditRecordKind"
            or "DirectoryStatus";

    private static bool IsStored(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsEnum || type.IsPrimitive || type == typeof(string) || type == typeof(decimal)
            || type == typeof(DateOnly) || type == typeof(TimeOnly) || type == typeof(DateTime);
    }

    private static AuditEntry Entry(string record, string action) => new(
        1, DateTime.UnixEpoch, "Rana", $"{record}.{action}", record, record == "Report" ? "New hires" : "Sami",
        AuditOutcome.Success, AuditSource.Web, RequestNumber: null, Changes: [], ShowsValues: true);

    private static HashSet<string> PlacesOf(string text) => [.. PlacePattern().Matches(text).Select(match => match.Value)];

    private static List<KeyValuePair<string, string?>> ReadArabic()
    {
        var set = new ResourceManager(typeof(Texts)).GetResourceSet(CultureInfo.GetCultureInfo("ar"), true, tryParents: false)!;
        return [.. set.Cast<System.Collections.DictionaryEntry>().Select(entry => KeyValuePair.Create((string)entry.Key, (string?)entry.Value))];
    }

    private static string SourceFolder([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "..", "src"));

    [GeneratedRegex(@"(?<![\w.])(?:Texts\.)?(T|Count)\(")]
    private static partial Regex CallPattern();

    [GeneratedRegex("\"([A-Z{][^\"]*\\.)\"")]
    private static partial Regex SentencePattern();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex PlacePattern();
}
