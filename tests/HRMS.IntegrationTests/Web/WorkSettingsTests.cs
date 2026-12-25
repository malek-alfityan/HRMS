using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Attendance;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The work settings page. There is one row for the whole system, so each test puts the agreed values back.</summary>
[Collection(DatabaseCollection.Name)]
public partial class WorkSettingsTests(TestDatabase database) : WebTest, IAsyncLifetime
{
    private const string Url = "/WorkSettings";

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (TestDatabase.IsAvailable)
        {
            await using var db = database.CreateContext();
            var settings = await db.WorkSettings.SingleAsync();
            settings.Update(new TimeOnly(8, 0), new TimeOnly(17, 0), 15, 15, WeekDays.Friday | WeekDays.Saturday);
            await db.SaveChangesAsync();
        }
    }

    [DatabaseFact]
    public async Task Migrations_CreateTheAgreedSettings()
    {
        var html = await HtmlAsync(await (await SignedInAsync(Roles.SystemAdministrator)).GetAsync(Url));

        Assert.Contains("value=\"08:00\"", html);
        Assert.Contains("value=\"17:00\"", html);
        Assert.Equal(["Friday", "Saturday"], CheckedDayPattern().Matches(html).Select(m => m.Groups[1].Value));
    }

    [DatabaseFact]
    public async Task Admin_ChangesTheSettings_AndTheChangeIsAudited()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.SystemAdministrator);

        var response = await SaveAsync(client, await VersionAsync(client), "09:00", "18:00", "Saturday", "Sunday");

        Assert.Equal(Url, response.Headers.Location?.OriginalString);
        Assert.Contains(UserMessages.WorkSettingsSaved, await HtmlAsync(await client.GetAsync(Url)));

        await using var db = database.CreateContext();
        var settings = await db.WorkSettings.SingleAsync();
        Assert.Equal((new TimeOnly(9, 0), new TimeOnly(18, 0)), (settings.WorkStart, settings.WorkEnd));
        Assert.Equal((10, 20), (settings.LateGraceMinutes, settings.EarlyArrivalMinutes));
        Assert.Equal(WeekDays.Saturday | WeekDays.Sunday, settings.WeekendDays);

        var log = await db.AuditLogs.SingleAsync(l => l.Action == "WorkSettings.Updated" && l.ActorUserId == user.Id);
        Assert.Contains("\"WeekendDays\":{\"old\":\"Friday, Saturday\",\"new\":\"Sunday, Saturday\"}", log.ChangesJson);
    }

    [DatabaseFact]
    public async Task SecondAdmin_WithAnOldPage_IsAskedToReload()
    {
        var client = await SignedInAsync(Roles.SystemAdministrator);
        var oldVersion = await VersionAsync(client);
        await SaveAsync(client, oldVersion, "09:00", "18:00", "Friday");

        var html = await HtmlAsync(await SaveAsync(client, oldVersion, "07:00", "15:00", "Friday"));

        Assert.Contains(UserMessages.RecordChangedByAnotherUser, html);
        await using var db = database.CreateContext();
        Assert.Equal(new TimeOnly(9, 0), (await db.WorkSettings.SingleAsync()).WorkStart);
    }

    [DatabaseFact]
    public async Task Problems_AppearNextToTheirField()
    {
        var client = await SignedInAsync(Roles.SystemAdministrator);
        var version = await VersionAsync(client);

        var wrongTimes = await HtmlAsync(await SaveAsync(client, version, "17:00", "08:00", "Friday"));
        Assert.Contains("data-valmsg-for=\"WorkEnd\" data-valmsg-replace=\"true\">The end of the work day must be after its start.", wrongTimes);

        var noWorkingDay = await HtmlAsync(await SaveAsync(client, version, "08:00", "17:00",
            "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"));
        Assert.Contains("data-valmsg-for=\"WeekendDays\" data-valmsg-replace=\"true\">Please leave at least one working day", noWorkingDay);
    }

    [DatabaseFact]
    public async Task HrManager_CannotPost()
    {
        var client = await SignedInAsync(Roles.HRManager);

        // The token comes from a page this user may open, so only the permission can stop the post.
        var response = await PostFormAsync(client, "/Account/ChangePassword", Url, []);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<string> VersionAsync(HttpClient client) =>
        VersionPattern().Match(await HtmlAsync(await client.GetAsync(Url))).Groups[1].Value;

    private static async Task<HttpResponseMessage> SaveAsync(
        HttpClient client, string version, string start, string end, params string[] weekend)
    {
        var token = AntiForgeryPattern().Match(await client.GetStringAsync(Url)).Groups[1].Value;

        return await client.PostAsync(Url, new FormUrlEncodedContent(
        [
            new("__RequestVerificationToken", token),
            new("RowVersion", version),
            new("WorkStart", start),
            new("WorkEnd", end),
            new("LateGraceMinutes", "10"),
            new("EarlyArrivalMinutes", "20"),
            .. weekend.Select(day => new KeyValuePair<string, string>("WeekendDays", day)),
        ]));
    }

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex VersionPattern();

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiForgeryPattern();

    [GeneratedRegex("value=\"(\\w+)\" checked=\"checked\"")]
    private static partial Regex CheckedDayPattern();
}
