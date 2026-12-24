using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.IntegrationTests.Database;

namespace HRMS.IntegrationTests.Web;

/// <summary>The "Transfer or promote" page, used like a browser does.</summary>
[Collection(DatabaseCollection.Name)]
public partial class EmployeeTransferTests(TestDatabase database) : WebTest
{
    [DatabaseFact]
    public async Task Officer_TransfersAManager_AndChoosesWhoTakesOver()
    {
        var (from, to) = (await AddDepartmentAsync("Old home"), await AddDepartmentAsync("New home"));
        var manager = await AddEmployeeAsync(from, "Lina", null);
        var report = await AddEmployeeAsync(from, "Sami", manager);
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
        var employee = await AddEmployeeAsync(await AddDepartmentAsync("Home"), "Sami", null);
        var client = await SignedInAsync(Roles.HRManager);
        var url = $"/Employees/Transfer/{employee}";

        var html = await HtmlAsync(await PostFormAsync(client, url, url, []));

        Assert.Contains("Please choose the type of change.", html);
        Assert.Contains("Please enter the effective date.", html);
        Assert.Contains("Please choose a position.", html);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Employees/Transfer/{int.MaxValue}")).StatusCode);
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

    private async Task<HttpClient> SignedInAsync(string role)
    {
        var user = await AddUserAsync(role);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        return client;
    }

    private async Task<(int DepartmentId, int PositionId)> AddDepartmentAsync(string name)
    {
        await using var db = database.CreateContext();
        var department = Department.Create(UniqueCode(), name);
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        var position = Position.Create(UniqueCode(), "Transfer position", departmentId: department.Id);
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        return (department.Id, position.Id);
    }

    private async Task<int> AddEmployeeAsync((int DepartmentId, int PositionId) home, string firstName, int? managerId)
    {
        await using var db = database.CreateContext();
        var number = UniqueCode();
        var employee = Employee.Create(number, firstName, "User", $"{number}@test.local", new DateOnly(2025, 1, 1),
            EmploymentStatus.Active, EmploymentType.FullTime, home.DepartmentId, home.PositionId, managerId);
        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee.Id;
    }

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();

    private static string UniqueCode() => $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
