using System.Net;

using HRMS.Application.Attendance;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Common;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>Choosing from the suggested holidays, with a fake service. Each test uses its own days, late in next August.</summary>
[Collection(DatabaseCollection.Name)]
public class SuggestedHolidaysTests(TestDatabase database) : WebTest
{
    private const string Url = "/PublicHolidays/Suggested";

    private static readonly int Year = DateTime.UtcNow.Year + 1;

    private readonly FakeSuggestions _service = new();

    protected override void ReplaceServices(IServiceCollection services) => services.AddSingleton<IHolidaySuggestions>(_service);

    [DatabaseFact]
    public async Task HrManager_AddsOnlyTheChosenOnes()
    {
        var friday = Enumerable.Range(22, 7).Select(day => new DateOnly(Year, 8, day)).Single(d => d.DayOfWeek == DayOfWeek.Friday);
        _service.Holidays = [new(friday, "Weekend day"), new(friday.AddDays(2), "First & best"), new(friday.AddDays(3), "Second")];
        var client = await SignedInAsync(Roles.HRManager);
        Assert.Contains($"href=\"{Url}?year={Year}\"", await client.GetStringAsync($"/PublicHolidays?year={Year}"));

        var page = await HtmlAsync(await client.GetAsync($"{Url}?year={Year}"));

        Assert.Equal(Year, _service.AskedFor);
        Assert.Contains("First & best", page);
        Assert.Single(page.Split("(weekend)")[1..]);
        Assert.DoesNotContain("checked=", page); // HR chooses every one.
        Assert.Empty(await FindAsync(friday, friday.AddDays(3))); // Opening the page adds nothing.

        var added = await PostAsync(client, chosen: [1, 2]);

        Assert.Equal($"/PublicHolidays?year={Year}", added.Headers.Location?.OriginalString);
        Assert.Contains("2 public holidays have been added.", await client.GetStringAsync($"/PublicHolidays?year={Year}"));
        Assert.Equal(
            [(friday.AddDays(2), "First & best", HolidaySource.Api), (friday.AddDays(3), "Second", HolidaySource.Api)],
            (await FindAsync(friday, friday.AddDays(3))).Select(h => (h.Date, h.NameEn, h.Source)));
        Assert.Equal(2, (await client.GetStringAsync($"{Url}?year={Year}")).Split("(already added)").Length - 1);
    }

    [DatabaseFact]
    public async Task DateThatWasAddedMeanwhile_AddsNothing_AndKeepsTheChoice()
    {
        var day = new DateOnly(Year, 8, 16);
        _service.Holidays = [new(day, "Suggested one"), new(day.AddDays(1), "Suggested two", IsEstimated: true)];
        var client = await SignedInAsync(Roles.HRManager);
        await using (var db = database.CreateContext())
        {
            db.PublicHolidays.Add(PublicHoliday.Create(day, "Added by hand"));
            await db.SaveChangesAsync();
        }

        var html = await HtmlAsync(await PostAsync(client, chosen: [0, 1]));

        Assert.Contains(UserMessages.HolidayDateInUse, html);
        Assert.Contains("(already added)", html);
        Assert.Single(html.Split("(estimated)")[1..]);
        Assert.Single(html.Split("checked=")[1..]); // The other one is still chosen.
        Assert.Equal("Added by hand", Assert.Single(await FindAsync(day, day.AddDays(1))).NameEn);
    }

    [DatabaseFact]
    public async Task NothingChosen_IsExplained_WithoutAskingTheServiceAgain()
    {
        var day = new DateOnly(Year, 8, 19);
        _service.Holidays = [new(day, "Not chosen")];
        var client = await SignedInAsync(Roles.HRManager);
        await client.GetAsync($"{Url}?year={Year}");
        _service.AskedFor = null;
        var fields = Fields(chosen: []);
        fields["Month"] = "8";

        var html = await HtmlAsync(await PostFormAsync(client, "/Account/ChangePassword", Url, fields));

        Assert.Contains(UserMessages.HolidayNotChosen, html);
        Assert.Contains("Not chosen", html);
        Assert.Matches("<option value=\"8\" selected", html); // The page stays on the chosen month.
        Assert.Null(_service.AskedFor);
        Assert.Empty(await FindAsync(day, day));
    }

    [DatabaseFact]
    public async Task ServiceThatFails_ShowsItsMessage_AndTheOtherPagesWork()
    {
        _service.Holidays = null;
        var client = await SignedInAsync(Roles.HRManager);

        var response = await client.GetAsync($"{Url}?year={Year}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await HtmlAsync(response);
        Assert.Contains(UserMessages.HolidayServiceNotAvailable, html);
        Assert.DoesNotContain("Add selected holidays", html);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/PublicHolidays")).StatusCode);
    }

    [DatabaseTheory]
    [InlineData("?year=1999")]
    [InlineData("")]
    public async Task OtherYears_AreNotAskedFor(string query)
    {
        var client = await SignedInAsync(Roles.HRManager);

        await client.GetAsync(Url + query);

        Assert.Equal(Services.GetRequiredService<CompanyClock>().Today.Year, _service.AskedFor);
    }

    [DatabaseTheory]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.SystemAdministrator)]
    public async Task OtherRoles_CannotOpenOrPost(string role)
    {
        _service.Holidays = [new(new DateOnly(Year, 8, 20), "Not allowed")];
        var client = await SignedInAsync(role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Url)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await PostFormAsync(client, "/Account/ChangePassword", Url, Fields(chosen: [0]))).StatusCode);
        Assert.Null(_service.AskedFor);
    }

    private Task<HttpResponseMessage> PostAsync(HttpClient client, int[] chosen) =>
        PostFormAsync(client, $"{Url}?year={Year}", Url, Fields(chosen));

    /// <summary>What the page sends: every suggestion, and a tick for the chosen ones.</summary>
    private Dictionary<string, string> Fields(int[] chosen)
    {
        var fields = new Dictionary<string, string> { ["Year"] = $"{Year}" };
        for (var i = 0; i < _service.Holidays!.Count; i++)
        {
            fields[$"Holidays[{i}].Date"] = $"{_service.Holidays[i].Date:yyyy-MM-dd}";
            fields[$"Holidays[{i}].Name"] = _service.Holidays[i].Name;
            fields[$"Holidays[{i}].IsEstimated"] = _service.Holidays[i].IsEstimated ? "true" : "false";
        }

        foreach (var i in chosen)
        {
            fields[$"Holidays[{i}].IsChosen"] = "true";
        }

        return fields;
    }

    private async Task<List<PublicHoliday>> FindAsync(DateOnly from, DateOnly to)
    {
        await using var db = database.CreateContext();
        return await db.PublicHolidays.Where(h => h.Date >= from && h.Date <= to).OrderBy(h => h.Date).ToListAsync();
    }

    private sealed class FakeSuggestions : IHolidaySuggestions
    {
        /// <summary>Null when the service fails.</summary>
        public IReadOnlyList<SuggestedHoliday>? Holidays { get; set; } = [];

        public int? AskedFor { get; set; }

        public Task<IReadOnlyList<SuggestedHoliday>> ListAsync(int year, CancellationToken cancellationToken = default)
        {
            AskedFor = year;
            return Holidays is null
                ? throw new DomainException(UserMessages.HolidayServiceNotAvailable)
                : Task.FromResult(Holidays);
        }
    }
}
