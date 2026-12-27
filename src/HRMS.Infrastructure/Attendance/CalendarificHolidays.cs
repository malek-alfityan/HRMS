using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Domain.Attendance;
using HRMS.Domain.Common;

using Microsoft.Extensions.Logging;

namespace HRMS.Infrastructure.Attendance;

/// <summary>The settings under Hrms:HolidayApi. Not a record, because a record would print the key.</summary>
internal sealed class HolidayApiSettings
{
    public required Uri BaseAddress { get; init; }

    /// <summary>Two letters, such as JO.</summary>
    public required string Country { get; init; }

    public required int TimeoutSeconds { get; init; }

    /// <summary>A secret, never in appsettings.json. Without it the site works and only the suggestions are not available.</summary>
    public string? ApiKey { get; init; }
}

/// <summary>
/// Reads the holidays from calendarific.com. It does not try again by itself: a failed request counts too,
/// and the free plan has 500 a month.
/// </summary>
internal sealed class CalendarificHolidays(
    HttpClient http, HolidayApiSettings settings, ILogger<CalendarificHolidays> logger)
    : IHolidaySuggestions
{
    /// <summary>The service writes this after the name when the date can still change. It must not be saved as part of the name.</summary>
    private const string EstimatedMark = "(Provisional)";

    public async Task<IReadOnlyList<SuggestedHoliday>> ListAsync(int year, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            logger.LogWarning("The holiday service has no API key. See docs/decisions/0005-holiday-service.md.");
            throw NotAvailable();
        }

        var answer = await GetAsync(year, settings.ApiKey, cancellationToken);
        if (answer?.Response?.Holidays is not { } holidays)
        {
            logger.LogWarning("The holiday service answered without a list of holidays.");
            throw NotAvailable();
        }

        var valid = holidays.Select(holiday => Convert(holiday, year)).OfType<SuggestedHoliday>().ToList();
        if (valid.Count < holidays.Count)
        {
            logger.LogWarning(
                "{Count} holidays from the holiday service were left out, because they are not valid.", holidays.Count - valid.Count);
        }

        return [.. valid.OrderBy(h => h.Date).DistinctBy(h => h.Date)];
    }

    private async Task<Answer?> GetAsync(int year, string apiKey, CancellationToken cancellationToken)
    {
        // The service takes the key only in the address, so the address must never be logged. HttpClient hides it by itself.
        var url = string.Create(
            CultureInfo.InvariantCulture,
            $"holidays?country={settings.Country}&year={year}&type=national&api_key={Uri.EscapeDataString(apiKey)}");

        try
        {
            using var response = await http.GetAsync(url, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadFromJsonAsync<Answer>(cancellationToken);
            }

            // 401 is a wrong key, 429 is the monthly limit.
            logger.LogWarning("The holiday service answered with status {StatusCode}.", (int)response.StatusCode);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)) // Our own time limit.
        {
            logger.LogWarning(exception, "The holiday service could not be used.");
        }

        throw NotAvailable();
    }

    // What comes from outside is checked before it is shown.
    private static SuggestedHoliday? Convert(Holiday? holiday, int year)
    {
        var name = holiday?.Name?.Trim();
        var isEstimated = name?.EndsWith(EstimatedMark, StringComparison.OrdinalIgnoreCase) == true;
        if (isEstimated)
        {
            name = name![..^EstimatedMark.Length].TrimEnd();
        }

        // Some dates come with a time, such as 2027-06-21T17:10:00+03:00.
        return name is { Length: > 0 and <= PublicHoliday.NameMaxLength }
            && holiday?.Date?.Iso is { Length: >= 10 } iso
            && DateOnly.TryParseExact(iso[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && date.Year == year
                ? new SuggestedHoliday(date, name, isEstimated)
                : null;
    }

    private static DomainException NotAvailable() => new(UserMessages.HolidayServiceNotAvailable);

    // The answer of the service: only the parts we use, and any of them can be missing.
    private sealed record Answer(AnswerBody? Response);

    private sealed record AnswerBody(IReadOnlyList<Holiday?>? Holidays);

    private sealed record Holiday(string? Name, HolidayDate? Date);

    private sealed record HolidayDate(string? Iso);
}
