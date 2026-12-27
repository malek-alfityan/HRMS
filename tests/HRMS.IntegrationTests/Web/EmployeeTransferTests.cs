using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.IntegrationTests.Database;

namespace HRMS.IntegrationTests.Web;

/// <summary>The "Transfer or promote" page, used like a browser does.</summary>
[Collection(DatabaseCollection.Name)]
public partial class EmployeeTransferTests(TestDatabase database) : WebTest
{
    [DatabaseFact]
    public async Task Officer_TransfersAManager_AndChoosesWhoTakesOver()
    {
        var (from, to) = (await database.AddHomeAsync("Old home"), await database.AddHomeAsync("New home"));
        var manager = await database.AddEmployeeAsync(from, null, firstName: "Lina");
        var report = await database.AddEmployeeAsync(from, manager, firstName: "Sami");
        var client = await SignedInAsync(Roles.HROfficer);
        var url = $"/Employees/Transfer/{manager}";

        Assert.Contains($"href=\"{url}\"", await client.GetStringAsync($"/Employees/Details/{manager}"));
        var page = await HtmlAsync(await client.GetAsync(url));
        Assert.Contains("1 employee reports directly to Lina User", page);
        Assert.Contains("id=\"leaving-department\" hidden", page);
        Assert.Matches("aria-current=\"page\"[^>]*>Employees<|href=\"/Employees\"[^>]*aria-current=\"page\"", page);

        var fields = new Dictionary<string, string>
        {
            ["Reason"] = "Transfer",
            ["EffectiveDate"] = "2025-06-01",
            ["DepartmentId"] = $"{to.DepartmentId}",
            ["PositionId"] = $"{to.PositionId}",
            ["RowVersion"] = RowVersionPattern().Match(page).Groups[1].Value,
        };
        var refused = await HtmlAsync(await PostFormAsync(client, url, url, fields));
        Assert.Contains(UserMessages.ReportsNeedAManager, refused);
        Assert.DoesNotContain("id=\"leaving-department\" hidden", refused); // Open, because the problem is there.

        fields["ReportsManagerEmployeeId"] = $"{report}";
        var saved = await PostFormAsync(client, url, url, fields);
        Assert.Equal($"/Employees/Details/{manager}", saved.Headers.Location?.OriginalString);
        var profile = await HtmlAsync(await client.GetAsync($"/Employees/Details/{manager}"));
        Assert.Contains(UserMessages.AssignmentChanged, profile);
        Assert.Contains("<dd>New home</dd>", profile);
        Assert.Contains("<td>Old home</td>", profile); // Still in the history.
    }

    [DatabaseFact]
    public async Task EmptyForm_ShowsWhatIsMissing()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync("Home"), null, firstName: "Sami");
        var client = await SignedInAsync(Roles.HRManager);
        var url = $"/Employees/Transfer/{employee}";

        var html = await HtmlAsync(await PostFormAsync(client, url, url, []));

        Assert.Contains("Please choose the type of change.", html);
        Assert.Contains("Please enter the effective date.", html);
        Assert.Contains("Please choose a position.", html);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Employees/Transfer/{int.MaxValue}")).StatusCode);
    }

    [DatabaseFact]
    public async Task HrUser_CannotPromoteThemselves()
    {
        var home = await database.AddHomeAsync();
        var higher = await database.AddHomeAsync("Higher home");
        var user = await AddUserAsync(Roles.HROfficer);
        var url = $"/Employees/Transfer/{await database.AddEmployeeAsync(home, userId: user.Id)}";

        Assert.Contains(UserMessages.OwnAssignmentChange, await HtmlAsync(await PromoteAsync(await SignedInAsync(user))));
        Assert.Equal(HttpStatusCode.Redirect, (await PromoteAsync(await SignedInAsync(Roles.HROfficer))).StatusCode);

        async Task<HttpResponseMessage> PromoteAsync(HttpClient client) => await PostFormAsync(client, url, url, new()
        {
            ["Reason"] = "Promotion",
            ["EffectiveDate"] = "2025-06-01",
            ["DepartmentId"] = $"{higher.DepartmentId}",
            ["PositionId"] = $"{higher.PositionId}",
            ["RowVersion"] = RowVersionPattern().Match(await client.GetStringAsync(url)).Groups[1].Value,
        });
    }

    [DatabaseTheory]
    [InlineData(Roles.Auditor)]
    [InlineData(Roles.DepartmentManager)]
    public async Task OtherRoles_CannotTransfer(string role)
    {
        var client = await SignedInAsync(role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Employees/Transfer/1")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await PostFormAsync(client, "/Account/ChangePassword", "/Employees/Transfer/1", [])).StatusCode);
    }

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();
}
