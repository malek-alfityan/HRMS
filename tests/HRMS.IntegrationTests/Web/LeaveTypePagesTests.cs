using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.LeaveManagement;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The leave type pages and their rules (UC-23), used through real forms like a browser does.</summary>
[Collection(DatabaseCollection.Name)]
public partial class LeaveTypePagesTests(TestDatabase database) : WebTest
{
    [DatabaseFact]
    public async Task HrManager_AddsEditsAndDeletes()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var name = UniqueName();

        var added = await PostFormAsync(client, "/LeaveTypes/Create", "/LeaveTypes/Create", Fields(name));
        await AssertBackOnListAsync(client, added, UserMessages.LeaveTypeAdded);
        var id = (await FindAsync(name)).Id;

        var fields = Fields(name);
        fields["DefaultDaysPerYear"] = "10";
        fields["IsActive"] = "false";
        fields["DaysAfterLongService"] = "12";
        fields["IsProrated"] = "true";
        fields["CarriesOver"] = "true";
        await AssertBackOnListAsync(client, await EditAsync(client, id, fields), UserMessages.LeaveTypeSaved);
        var type = await FindAsync(name);
        Assert.Equal((10, false, true, 3), (type.DefaultDaysPerYear, type.IsActive, type.UsesBalance, type.MaxPastDays));
        Assert.Equal((12, true, true), (type.DaysAfterLongService, type.IsProrated, type.CarriesOver));

        var deleted = await PostFormAsync(client, $"/LeaveTypes/Delete/{id}", $"/LeaveTypes/Delete/{id}", []);
        await AssertBackOnListAsync(client, deleted, UserMessages.LeaveTypeDeleted);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/LeaveTypes/Edit/{id}")).StatusCode);

        // The name of a deleted type is free again.
        Assert.Equal(HttpStatusCode.Redirect,
            (await PostFormAsync(client, "/LeaveTypes/Create", "/LeaveTypes/Create", Fields(name))).StatusCode);
    }

    [DatabaseFact]
    public async Task Problems_AppearNextToTheirField()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var name = UniqueName();
        await PostFormAsync(client, "/LeaveTypes/Create", "/LeaveTypes/Create", Fields(name));

        var duplicate = await PostFormAsync(client, "/LeaveTypes/Create", "/LeaveTypes/Create", Fields(name));
        Assert.Contains($"data-valmsg-for=\"NameEn\" data-valmsg-replace=\"true\">{UserMessages.LeaveTypeNameInUse}", await HtmlAsync(duplicate));

        var withoutDays = Fields(UniqueName());
        withoutDays["DefaultDaysPerYear"] = "";
        var html = await HtmlAsync(await PostFormAsync(client, "/LeaveTypes/Create", "/LeaveTypes/Create", withoutDays));
        Assert.Contains("data-valmsg-for=\"DefaultDaysPerYear\" data-valmsg-replace=\"true\">Please enter the days per year", html);
    }

    [DatabaseFact]
    public async Task UsedType_KeepsItsBalanceChoice_AndCannotBeDeleted()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var name = UniqueName();
        var id = await AddTypeAsync(name);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        await using (var db = database.CreateContext())
        {
            db.LeaveBalances.Add(LeaveBalance.Create(employee, id, 2026, 5));
            await db.SaveChangesAsync();
        }

        var page = await client.GetStringAsync($"/LeaveTypes/Edit/{id}");
        Assert.Contains("already has balances or requests", page);
        Assert.DoesNotContain($"/LeaveTypes/Delete/{id}", page);

        var fields = Fields(name);
        fields["UsesBalance"] = "false";
        Assert.Contains(UserMessages.LeaveTypeBalanceFixed, await HtmlAsync(await EditAsync(client, id, fields)));
        var delete = await PostFormAsync(client, $"/LeaveTypes/Delete/{id}", $"/LeaveTypes/Delete/{id}", []);
        Assert.Contains(UserMessages.LeaveTypeInUse, await HtmlAsync(delete));

        // Everything else can still change.
        fields["UsesBalance"] = "true";
        fields["IsActive"] = "false";
        Assert.Equal(HttpStatusCode.Redirect, (await EditAsync(client, id, fields)).StatusCode);
        Assert.False((await FindAsync(name)).IsActive);
    }

    [DatabaseFact]
    public async Task OldPage_DoesNotOverwriteANewerChange()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var name = UniqueName();
        var id = await AddTypeAsync(name);
        var oldPage = Fields(name);
        oldPage["RowVersion"] = VersionIn(await client.GetStringAsync($"/LeaveTypes/Edit/{id}"));
        var newer = Fields(name);
        newer["DefaultDaysPerYear"] = "20";
        await EditAsync(client, id, newer);

        var response = await PostFormAsync(client, $"/LeaveTypes/Edit/{id}", $"/LeaveTypes/Edit/{id}", oldPage);

        Assert.Contains(UserMessages.RecordChangedByAnotherUser, await HtmlAsync(response));
        Assert.Equal(20, (await FindAsync(name)).DefaultDaysPerYear);
    }

    [DatabaseTheory]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.SystemAdministrator)]
    public async Task OtherRoles_CannotOpenOrPost(string role)
    {
        var client = await SignedInAsync(role);
        var name = UniqueName();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/LeaveTypes")).StatusCode);
        var response = await PostFormAsync(client, "/", "/LeaveTypes/Create", Fields(name));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var db = database.CreateContext();
        Assert.False(await db.LeaveTypes.AnyAsync(t => t.NameEn == name));
    }

    private static async Task<HttpResponseMessage> EditAsync(HttpClient client, int id, Dictionary<string, string> fields)
    {
        var url = $"/LeaveTypes/Edit/{id}";
        fields["RowVersion"] = VersionIn(await client.GetStringAsync(url));
        return await PostFormAsync(client, url, url, fields);
    }

    private static async Task AssertBackOnListAsync(HttpClient client, HttpResponseMessage response, string message)
    {
        Assert.Equal("/LeaveTypes", response.Headers.Location?.OriginalString);
        Assert.Contains(message, await HtmlAsync(await client.GetAsync("/LeaveTypes")));
    }

    private async Task<int> AddTypeAsync(string name)
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create(name, null, true, true, 5, false);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        return type.Id;
    }

    private async Task<LeaveType> FindAsync(string name)
    {
        await using var db = database.CreateContext();
        return await db.LeaveTypes.SingleAsync(t => t.NameEn == name);
    }

    private static Dictionary<string, string> Fields(string name) => new()
    {
        ["NameEn"] = name,
        ["NameAr"] = "نوع",
        ["IsPaid"] = "true",
        ["UsesBalance"] = "true",
        ["DefaultDaysPerYear"] = "5",
        ["MaxPastDays"] = "3",
        ["IsActive"] = "true",
    };

    private static string UniqueName() => $"Type {TestData.UniqueCode()}";

    private static string VersionIn(string html) => WebUtility.HtmlDecode(RowVersionPattern().Match(html).Groups[1].Value);

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();
}
