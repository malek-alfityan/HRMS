using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Organization;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The department pages, used through real forms like a browser does.</summary>
[Collection(DatabaseCollection.Name)]
public class DepartmentPagesTests(TestDatabase database) : WebTest
{
    [DatabaseFact]
    public async Task HrManager_AddsEditsAndDeletes()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var code = UniqueCode();

        var added = await PostFormAsync(client, "/Departments/Create", "/Departments/Create", Fields(code, "First name"));
        await AssertBackOnListAsync(client, added, UserMessages.DepartmentAdded);

        var id = (await FindAsync(code)).Id;
        var fields = Fields(code, "Second name");
        fields["IsActive"] = "false";
        var saved = await PostFormAsync(client, $"/Departments/Edit/{id}", $"/Departments/Edit/{id}", fields);
        await AssertBackOnListAsync(client, saved, UserMessages.DepartmentSaved);

        var department = await FindAsync(code);
        Assert.Equal(("Second name", false), (department.NameEn, department.IsActive));
        var editPage = await client.GetStringAsync($"/Departments/Edit/{id}");
        Assert.Contains("value=\"false\" selected=\"selected\"", editPage);
        Assert.Contains($"href=\"/Departments/Delete/{id}\"", editPage);

        var deleted = await PostFormAsync(client, $"/Departments/Delete/{id}", $"/Departments/Delete/{id}", []);
        await AssertBackOnListAsync(client, deleted, UserMessages.DepartmentDeleted);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Departments/Edit/{id}")).StatusCode);
    }

    [DatabaseFact]
    public async Task Problems_AppearNextToTheirField_AndKeepWhatWasTyped()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var code = UniqueCode();
        await PostFormAsync(client, "/Departments/Create", "/Departments/Create", Fields(code, "First"));

        var duplicate = await HtmlAsync(await PostFormAsync(client, "/Departments/Create", "/Departments/Create", Fields(code, "Typed name")));
        Assert.Contains($"data-valmsg-for=\"Code\" data-valmsg-replace=\"true\">{UserMessages.DepartmentCodeInUse}", duplicate);
        Assert.Contains("value=\"Typed name\"", duplicate);

        var invalid = Fields(UniqueCode(), string.Empty);
        invalid["MaxLeavePercent"] = "101";
        var html = await HtmlAsync(await PostFormAsync(client, "/Departments/Create", "/Departments/Create", invalid));
        Assert.Contains("Please enter the English name.", html);
        Assert.Contains("The percentage must be between 1 and 100.", html);
    }

    [DatabaseTheory]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.SystemAdministrator)]
    public async Task OtherRoles_CannotOpenOrPost(string role)
    {
        var client = await SignedInAsync(role);
        var code = UniqueCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Departments")).StatusCode);

        // The token comes from a page this user may open, so only the permission can stop the post.
        var response = await PostFormAsync(client, "/Account/ChangePassword", "/Departments/Create", Fields(code, "Not allowed"));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var db = database.CreateContext();
        Assert.False(await db.Departments.AnyAsync(d => d.Code == code));
    }

    private async Task<HttpClient> SignedInAsync(string role)
    {
        var user = await AddUserAsync(role);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        return client;
    }

    private static async Task AssertBackOnListAsync(HttpClient client, HttpResponseMessage response, string message)
    {
        Assert.Equal("/Departments", response.Headers.Location?.OriginalString);
        Assert.Contains(message, await HtmlAsync(await client.GetAsync("/Departments")));
    }

    private async Task<Department> FindAsync(string code)
    {
        await using var db = database.CreateContext();
        return await db.Departments.SingleAsync(d => d.Code == code);
    }

    private static Dictionary<string, string> Fields(string code, string name) => new()
    {
        ["Code"] = code,
        ["NameEn"] = name,
        ["MaxLeavePercent"] = "20",
        ["IsActive"] = "true",
    };

    private static string UniqueCode() => $"W{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
