using System.Net;
using System.Text;

using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Domain.Common;
using HRMS.Infrastructure;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HRMS.IntegrationTests.ExternalServices;

/// <summary>The real client and its settings, with a fake service instead of the network.</summary>
public sealed class HolidaySuggestionsTests
{
    private const string Key = "secret+key";

    private readonly LogText _logs = new();

    [Fact]
    public async Task Holidays_AreReadByDate_AndTheRequestIsRight()
    {
        Uri? address = null;

        var holidays = await ListAsync(request =>
        {
            address = request.RequestUri;
            return Json("""
                {
                  "meta": { "code": 200 },
                  "response": {
                    "holidays": [
                      { "name": "Independence Day", "date": { "iso": "2027-05-25" }, "type": ["National holiday"] },
                      { "name": " Eid al-Fitr (Provisional) ", "date": { "iso": "2027-03-09T00:00:00+03:00" }, "type": ["National holiday"] },
                      { "name": "Another name", "date": { "iso": "2027-05-25" } }
                    ]
                  }
                }
                """);
        });

        Assert.Equal([new(new(2027, 3, 9), "Eid al-Fitr", IsEstimated: true), new(new(2027, 5, 25), "Independence Day")], holidays);
        Assert.Equal(
            "https://calendarific.com/api/v2/holidays?country=JO&year=2027&type=national&api_key=secret%2Bkey", address!.AbsoluteUri);
    }

    [Fact]
    public async Task HolidaysThatAreNotValid_AreLeftOut()
    {
        var holidays = await ListAsync(_ => Json($$"""
            {
              "response": {
                "holidays": [
                  null,
                  { "date": { "iso": "2027-01-01" } },
                  { "name": "  ", "date": { "iso": "2027-01-01" } },
                  { "name": "(Provisional)", "date": { "iso": "2027-01-01" } },
                  { "name": "{{new string('x', 101)}}", "date": { "iso": "2027-01-01" } },
                  { "name": "No date" },
                  { "name": "Wrong date", "date": { "iso": "2027-02-30" } },
                  { "name": "Another year", "date": { "iso": "2026-05-01" } },
                  { "name": "Labour Day", "date": { "iso": "2027-05-01" } }
                ]
              }
            }
            """));

        Assert.Equal([new(new(2027, 5, 1), "Labour Day")], holidays);
        Assert.Contains("8 holidays", _logs.ToString());
    }

    [Fact]
    public async Task YearWithoutHolidays_IsAnEmptyList() =>
        Assert.Empty(await ListAsync(_ => Json("""{ "response": { "holidays": [] } }""")));

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)] // Wrong key.
    [InlineData(HttpStatusCode.TooManyRequests)] // The monthly limit.
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task ErrorOfTheService_IsOneClearMessage(HttpStatusCode status)
    {
        await AssertNotAvailableAsync(_ => new HttpResponseMessage(status));

        Assert.Contains($"status {(int)status}", _logs.ToString());
    }

    [Theory]
    [InlineData("<html>Maintenance</html>")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{ "response": [] }""")]
    public async Task AnswerThatCannotBeRead_IsOneClearMessage(string body) =>
        await AssertNotAvailableAsync(_ => Json(body));

    [Fact]
    public async Task HugeAnswer_IsRefused() => await AssertNotAvailableAsync(_ => Json(new string(' ', 1024 * 1024) + "{}"));

    [Fact]
    public async Task NoNetwork_IsOneClearMessage() =>
        await AssertNotAvailableAsync(_ => throw new HttpRequestException("No such host is known."));

    [Fact]
    public async Task SlowService_IsNotWaitedForLongerThanTheLimit() =>
        await AssertNotAvailableAsync(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return Json("{}");
        });

    [Fact]
    public async Task UserWhoLeaves_StopsTheRequest()
    {
        using var left = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ListAsync(
            async (_, cancellationToken) =>
            {
                await left.CancelAsync();
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return Json("{}");
            },
            cancellationToken: left.Token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task WithoutAKey_TheServiceIsNotAsked(string? key)
    {
        var isAsked = false;

        await AssertNotAvailableAsync(
            (_, _) =>
            {
                isAsked = true;
                return Task.FromResult(Json("{}"));
            },
            key);

        Assert.False(isAsked);
    }

    [Fact]
    public async Task Key_IsNeverLogged()
    {
        await ListAsync(_ => Json("""{ "response": { "holidays": [] } }"""));
        await AssertNotAvailableAsync(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        await AssertNotAvailableAsync(_ => throw new HttpRequestException("No such host is known."));

        var logs = _logs.ToString();
        Assert.Contains("calendarific.com", logs); // HttpClient does log its requests.
        Assert.DoesNotContain("secret", logs);
    }

    private Task AssertNotAvailableAsync(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        AssertNotAvailableAsync((request, _) => Task.FromResult(answer(request)));

    private async Task AssertNotAvailableAsync(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer, string? key = Key)
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => ListAsync(answer, key));
        Assert.Equal(UserMessages.HolidayServiceNotAvailable, error.Message);
    }

    private Task<IReadOnlyList<SuggestedHoliday>> ListAsync(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        ListAsync((request, _) => Task.FromResult(answer(request)));

    private async Task<IReadOnlyList<SuggestedHoliday>> ListAsync(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer,
        string? key = Key,
        CancellationToken cancellationToken = default)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")) // The real settings of the site.
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Hrms"] = "Not used here",
                ["Hrms:HolidayApi:TimeoutSeconds"] = "1",
                ["Hrms:HolidayApi:ApiKey"] = key,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(_logs));
        services.AddInfrastructure(configuration);
        services.AddHttpClient(nameof(IHolidaySuggestions))
            .ConfigurePrimaryHttpMessageHandler(() => new FakeService(answer));

        await using var provider = services.BuildServiceProvider();
        return await provider.GetRequiredService<IHolidaySuggestions>().ListAsync(2027, cancellationToken);
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class FakeService(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            answer(request, cancellationToken);
    }

    /// <summary>Everything that was logged, as one text.</summary>
    private sealed class LogText : ILoggerProvider, ILogger
    {
        private readonly StringBuilder _text = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            _text.AppendLine(state.ToString());
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _text.AppendLine(formatter(state, exception)).AppendLine(exception?.ToString());

        public void Dispose()
        {
        }

        public override string ToString() => _text.ToString();
    }
}
