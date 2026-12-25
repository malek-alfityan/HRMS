using System.Globalization;
using System.Net;

using HRMS.Application.Attendance.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Attendance;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>The public holiday pages and the working days that follow from them. Each test uses its own month of next year.</summary>
[Collection(DatabaseCollection.Name)]
public class PublicHolidayTests(TestDatabase database) : WebTest
{
    private const string AddUrl = "/PublicHolidays/Create";

    private static readonly int Year = DateTime.UtcNow.Year + 1;

    [DatabaseFact]
    public async Task HrManager_AddsRenamesAndDeletes()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.HRManager);
        var first = new DateOnly(Year, 3, 1);

        var added = await AddAsync(client, first, first.AddDays(2), "Eid holiday");

        await AssertBackOnListAsync(client, added, UserMessages.HolidayAdded);
        var days = await FindAsync(first, first.AddDays(2));
        Assert.Equal([first, first.AddDays(1), first.AddDays(2)], days.Select(d => d.Date));

        var editUrl = $"/PublicHolidays/Edit/{days[0].Id}";
        var renamed = await PostFormAsync(client, editUrl, editUrl, new() { ["NameEn"] = "Eid al-Fitr", ["NameAr"] = "عيد الفطر" });
        await AssertBackOnListAsync(client, renamed, UserMessages.HolidaySaved);

        var deleteUrl = $"/PublicHolidays/Delete/{days[1].Id}";
        var deleted = await PostFormAsync(client, deleteUrl, deleteUrl, []);
        await AssertBackOnListAsync(client, deleted, UserMessages.HolidayDeleted);

        var left = await FindAsync(first, first.AddDays(2));
        Assert.Equal(["Eid al-Fitr", "Eid holiday"], left.Select(d => d.NameEn));
        await using var db = database.CreateContext();
        var actions = await db.AuditLogs.Where(l => l.ActorUserId == user.Id && l.EntityName == "PublicHoliday")
            .OrderBy(l => l.Id).Select(l => l.Action).ToListAsync();
        Assert.Equal(
            ["PublicHoliday.Created", "PublicHoliday.Created", "PublicHoliday.Created", "PublicHoliday.Updated", "PublicHoliday.Deleted"],
            actions);
    }

    [DatabaseFact]
    public async Task PeriodThatTouchesAnExistingHoliday_AddsNothing()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var taken = new DateOnly(Year, 4, 10);
        await AddAsync(client, taken, null, "First");

        var html = await HtmlAsync(await AddAsync(client, taken.AddDays(-2), taken.AddDays(2), "Second"));

        Assert.Contains($"data-valmsg-for=\"From\" data-valmsg-replace=\"true\">{UserMessages.HolidayDateInUse}", html);
        Assert.Equal("First", Assert.Single(await FindAsync(taken.AddDays(-2), taken.AddDays(2))).NameEn);
    }

    [DatabaseTheory]
    [InlineData(0, -1, "To", UserMessages.HolidayEndBeforeStart)]
    [InlineData(0, 14, "To", UserMessages.HolidayTooLong)]
    [InlineData(-1200, -1200, "From", UserMessages.HolidayDateNotValid)]
    public async Task WrongPeriod_IsRefusedNextToTheField(int firstDay, int lastDay, string field, string message)
    {
        var client = await SignedInAsync(Roles.HRManager);
        var date = new DateOnly(Year, 5, 1);

        var html = await HtmlAsync(await AddAsync(client, date.AddDays(firstDay), date.AddDays(lastDay), "Wrong"));

        Assert.Contains($"data-valmsg-for=\"{field}\" data-valmsg-replace=\"true\">{message}", html);
        await using var db = database.CreateContext();
        Assert.False(await db.PublicHolidays.AnyAsync(h => h.NameEn == "Wrong"));
    }

    [DatabaseFact]
    public async Task WorkingDays_LeaveOutWeekendsAndHolidays()
    {
        var sunday = Enumerable.Range(1, 7).Select(day => new DateOnly(Year, 6, day)).Single(d => d.DayOfWeek == DayOfWeek.Sunday);
        await using var db = database.CreateContext();
        db.PublicHolidays.AddRange(
            PublicHoliday.Create(sunday.AddDays(2), "On a Tuesday"),
            PublicHoliday.Create(sunday.AddDays(5), "On a Friday")); // Already a weekend day: not taken away twice.
        await db.SaveChangesAsync();
        using var scope = Services.CreateScope();
        var calendar = scope.ServiceProvider.GetRequiredService<IWorkCalendar>();

        var days = await calendar.ListWorkingDaysAsync(sunday, sunday.AddDays(7));

        Assert.Equal([sunday, sunday.AddDays(1), sunday.AddDays(3), sunday.AddDays(4), sunday.AddDays(7)], days);
        Assert.Empty(await calendar.ListWorkingDaysAsync(sunday.AddDays(5), sunday.AddDays(6)));
        Assert.Empty(await calendar.ListWorkingDaysAsync(sunday, sunday.AddDays(-1)));
    }

    [DatabaseTheory]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.SystemAdministrator)]
    public async Task OtherRoles_CannotPost(string role)
    {
        var client = await SignedInAsync(role);

        // The token comes from a page this user may open, so only the permission can stop the post.
        var response = await PostFormAsync(client, "/Account/ChangePassword", AddUrl, Fields(new DateOnly(Year, 7, 1), null, "Not allowed"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, DateOnly from, DateOnly? to, string name) =>
        PostFormAsync(client, AddUrl, AddUrl, Fields(from, to, name));

    private static Dictionary<string, string> Fields(DateOnly from, DateOnly? to, string name) => new()
    {
        ["NameEn"] = name,
        ["From"] = Text(from),
        ["To"] = to is null ? string.Empty : Text(to.Value),
    };

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task AssertBackOnListAsync(HttpClient client, HttpResponseMessage response, string message)
    {
        var address = response.Headers.Location?.OriginalString;
        Assert.Equal($"/PublicHolidays?year={Year}", address);
        Assert.Contains(message, await HtmlAsync(await client.GetAsync(address)));
    }

    private async Task<List<PublicHoliday>> FindAsync(DateOnly from, DateOnly to)
    {
        await using var db = database.CreateContext();
        return await db.PublicHolidays.Where(h => h.Date >= from && h.Date <= to).OrderBy(h => h.Date).ToListAsync();
    }
}
