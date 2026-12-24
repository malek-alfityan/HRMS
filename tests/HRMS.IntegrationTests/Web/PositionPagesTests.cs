using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Organization;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The position pages, used through real forms like a browser does.</summary>
[Collection(DatabaseCollection.Name)]
public class PositionPagesTests(TestDatabase database) : WebTest
{
    [DatabaseFact]
    public async Task HrManager_AddsEditsAndDeletes()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var code = UniqueCode();

        var added = await PostFormAsync(client, "/Positions/Create", "/Positions/Create", Fields(code, "First title"));
        await AssertBackOnListAsync(client, added, UserMessages.PositionAdded);

        var id = (await FindAsync(code)).Id;
        var fields = Fields(code, "Second title");
        fields["IsActive"] = "false";
        var saved = await PostFormAsync(client, $"/Positions/Edit/{id}", $"/Positions/Edit/{id}", fields);
        await AssertBackOnListAsync(client, saved, UserMessages.PositionSaved);

        var position = await FindAsync(code);
        Assert.Equal(("Second title", false), (position.TitleEn, position.IsActive));
        var editPage = await client.GetStringAsync($"/Positions/Edit/{id}");
        Assert.Contains("value=\"false\" selected=\"selected\"", editPage);
        Assert.Contains($"href=\"/Positions/Delete/{id}\"", editPage);

        var deleted = await PostFormAsync(client, $"/Positions/Delete/{id}", $"/Positions/Delete/{id}", []);
        await AssertBackOnListAsync(client, deleted, UserMessages.PositionDeleted);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Positions/Edit/{id}")).StatusCode);
    }

    [DatabaseFact]
    public async Task Problems_AppearNextToTheirField_AndKeepWhatWasTyped()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var code = UniqueCode();
        await PostFormAsync(client, "/Positions/Create", "/Positions/Create", Fields(code, "First"));

        var duplicate = await HtmlAsync(await PostFormAsync(client, "/Positions/Create", "/Positions/Create", Fields(code, "Typed title")));
        Assert.Contains($"data-valmsg-for=\"Code\" data-valmsg-replace=\"true\">{UserMessages.PositionCodeInUse}", duplicate);
        Assert.Contains("value=\"Typed title\"", duplicate);

        var invalid = Fields(UniqueCode(), string.Empty);
        invalid["Grade"] = new string('G', 21);
        var html = await HtmlAsync(await PostFormAsync(client, "/Positions/Create", "/Positions/Create", invalid));
        Assert.Contains("Please enter the English title.", html);
        Assert.Contains("The grade must be 20 characters or fewer.", html);
    }

    [DatabaseTheory]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.SystemAdministrator)]
    public async Task OtherRoles_CannotOpenOrPost(string role)
    {
        var client = await SignedInAsync(role);
        var code = UniqueCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Positions")).StatusCode);

        // The token comes from a page this user may open, so only the permission can stop the post.
        var response = await PostFormAsync(client, "/Account/ChangePassword", "/Positions/Create", Fields(code, "Not allowed"));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var db = database.CreateContext();
        Assert.False(await db.Positions.AnyAsync(d => d.Code == code));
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
        Assert.Equal("/Positions", response.Headers.Location?.OriginalString);
        Assert.Contains(message, await HtmlAsync(await client.GetAsync("/Positions")));
    }

    private async Task<Position> FindAsync(string code)
    {
        await using var db = database.CreateContext();
        return await db.Positions.SingleAsync(d => d.Code == code);
    }

    private static Dictionary<string, string> Fields(string code, string name) => new()
    {
        ["Code"] = code,
        ["TitleEn"] = name,
        ["Grade"] = "G3",
        ["IsActive"] = "true",
    };

    private static string UniqueCode() => $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
