using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Domain.Employees;
using HRMS.IntegrationTests.Database;

using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>The reports about employees: who opens them, whose employees they show, and what the filters do.</summary>
[Collection(DatabaseCollection.Name)]
public partial class EmployeeReportTests(TestDatabase database) : WebTest
{
    [DatabaseTheory]
    [InlineData(Roles.HRManager, HttpStatusCode.OK)]
    [InlineData(Roles.HROfficer, HttpStatusCode.OK)]
    [InlineData(Roles.DepartmentManager, HttpStatusCode.OK)]
    [InlineData(Roles.Auditor, HttpStatusCode.OK)]
    [InlineData(Roles.Employee, HttpStatusCode.Forbidden)]
    [InlineData(Roles.SystemAdministrator, HttpStatusCode.Forbidden)]
    public async Task OnlyTheRolesWithReports_OpenThem(string role, HttpStatusCode expected)
    {
        var client = await SignedInAsync(role);

        foreach (var page in new[] { "", "/Directory", "/ByPosition", "/NewHires" })
        {
            Assert.Equal(expected, (await client.GetAsync($"/Reports{page}")).StatusCode);
        }
    }

    [DatabaseFact]
    public async Task Directory_ShowsTheTeam_AndFiltersIt()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var other = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id, firstName: "Boss");
        await AddAsync("Active");
        await AddAsync("Contract", contractEndDate: TestData.HireDate.AddYears(9));
        await AddAsync("Probation", EmploymentStatus.Probation, other);
        await AddAsync("Suspended", EmploymentStatus.Suspended);
        await database.EndServiceAsync(await AddAsync("Left"));
        await database.DeleteEmployeeAsync(await AddAsync("Deleted"));
        await database.AddEmployeeAsync(home, firstName: "Stranger"); // Same department, but reports to nobody.
        var today = Services.GetRequiredService<CompanyClock>().Today;
        await database.AddLeaveAsync(await AddAsync("Away"), today, today, isApproved: true);

        await ExpectAsync("", "Active", "Away", "Contract", "Probation", "Suspended");
        await ExpectAsync("&status=All", "Active", "Away", "Contract", "Left", "Probation", "Suspended");
        await ExpectAsync("&status=Active", "Active", "Away", "Contract");
        await ExpectAsync("&status=Probation", "Probation");
        await ExpectAsync("&status=OnLeave", "Away");
        await ExpectAsync("&status=Suspended", "Suspended");
        await ExpectAsync("&status=Terminated", "Left");
        await ExpectAsync("&type=Contract", "Contract");
        await ExpectAsync($"&departmentId={other.DepartmentId}", "Probation");
        await ExpectAsync($"&positionId={other.PositionId}", "Probation");
        await ExpectAsync($"&departmentId={other.DepartmentId}&status=Active");
        await ExpectAsync("&descending=true", "Suspended", "Probation", "Contract", "Away", "Active");

        var html = await HtmlAsync(await client.GetAsync("/Reports/Directory"));
        Assert.Contains("5 employees", html);
        Assert.Contains("Boss User", html); // The manager of the team.
        Assert.Single(OnLeavePattern().Matches(html));

        async Task<int> AddAsync(
            string name, EmploymentStatus status = EmploymentStatus.Active, TestHome? place = null, DateOnly? contractEndDate = null) =>
            await database.AddEmployeeAsync(
                place ?? home, managerId, firstName: name, status: status, contractEndDate: contractEndDate);

        async Task ExpectAsync(string filters, params string[] names) =>
            Assert.Equal(names, Names(await HtmlAsync(await client.GetAsync($"/Reports/Directory?sort=Name{filters}"))));
    }

    [DatabaseFact]
    public async Task Directory_KeepsTheFilters_OnTheNextPage()
    {
        var home = await database.AddHomeAsync();
        for (var i = 0; i < IEmployeeReports.PageSize + 1; i++)
        {
            await database.AddEmployeeAsync(home, firstName: $"Person{i:00}");
        }

        var client = await SignedInAsync(Roles.HRManager);
        var html = await HtmlAsync(await client.GetAsync($"/Reports/Directory?departmentId={home.DepartmentId}&sort=Name"));

        Assert.Equal(IEmployeeReports.PageSize, Names(html).Count);
        Assert.Contains("Page 1 of 2", html);
        var next = NextPattern().Match(html).Groups[1].Value;
        Assert.Equal(["Person20"], Names(await HtmlAsync(await client.GetAsync(next))));
    }

    [DatabaseFact]
    public async Task ByPosition_AddsUpToTheActiveEmployeesOfTheDashboard()
    {
        var name = $"Unit {TestData.UniqueCode()}";
        var home = await database.AddHomeAsync(name);
        await database.AddEmployeeAsync(home);
        await database.AddEmployeeAsync(home);
        await database.AddEmployeeAsync(home, status: EmploymentStatus.Probation);
        await database.AddEmployeeAsync(home, status: EmploymentStatus.Suspended);
        await database.EndServiceAsync(await database.AddEmployeeAsync(home));
        var client = await SignedInAsync(Roles.HRManager);

        var one = Rows(await HtmlAsync(await client.GetAsync($"/Reports/ByPosition?departmentId={home.DepartmentId}")));
        Assert.Equal([(name, 2, 1, 3), ("Test position", 2, 1, 3)], one);

        var all = Rows(await HtmlAsync(await client.GetAsync("/Reports/ByPosition")));
        var dashboard = await HtmlAsync(await client.GetAsync("/Dashboard"));
        Assert.Contains((name, 2, 1, 3), all);
        Assert.Equal("All departments", all[^1].Name);
        Assert.Equal(ActivePattern().Match(dashboard).Groups[1].Value, $"{all[^1].Total}");
    }

    [DatabaseFact]
    public async Task NewHires_AreTheOnesTheDashboardCounts()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var other = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        await AddAsync("Before", 9);
        await AddAsync("First", 10);
        await database.EndServiceAsync(await AddAsync("Left", 15));
        await AddAsync("Last", 20, other);
        await AddAsync("After", 21);

        var dashboard = await HtmlAsync(await client.GetAsync("/Dashboard?from=2031-03-10&to=2031-03-20"));
        var link = WebUtility.HtmlDecode(HiresLinkPattern().Match(dashboard).Groups[1].Value);
        var html = await HtmlAsync(await client.GetAsync(link));

        Assert.Contains("3 hired from 10/03/2031 to 20/03/2031", html);
        Assert.Equal(["Last", "Left", "First"], Names(html)); // Newest first.
        Assert.Equal(["First", "Left", "Last"], Names(await HtmlAsync(await client.GetAsync($"{link}&descending=false"))));
        Assert.Equal(["Last"], Names(await HtmlAsync(await client.GetAsync($"{link}&departmentId={other.DepartmentId}"))));
        Assert.Contains(
            "Nobody was hired in this period.",
            await HtmlAsync(await client.GetAsync("/Reports/NewHires?from=2031-04-01&to=2031-04-30")));

        async Task<int> AddAsync(string name, int day, TestHome? place = null) =>
            await database.AddEmployeeAsync(place ?? home, managerId, firstName: name, hireDate: new DateOnly(2031, 3, day));
    }

    private static List<string> Names(string html) =>
        [.. NamePattern().Matches(html).Select(match => match.Groups[1].Value)];

    private static List<(string Name, int Active, int Probation, int Total)> Rows(string html) =>
        [.. RowPattern().Matches(html).Select(match => (
            match.Groups[1].Value,
            int.Parse(match.Groups[2].Value),
            int.Parse(match.Groups[3].Value),
            int.Parse(match.Groups[4].Value)))];

    [GeneratedRegex("class=\"stacked-title\"><a [^>]*>(\\S+) User</a>")]
    private static partial Regex NamePattern();

    [GeneratedRegex("status-leave\">On leave<")]
    private static partial Regex OnLeavePattern();

    [GeneratedRegex("href=\"([^\"]*page=2[^\"]*)\"")]
    private static partial Regex NextPattern();

    [GeneratedRegex("<th scope=\"row(?:group)?\">([^<]+)</th>\\s*<td>(\\d+)</td>\\s*<td>(\\d+)</td>\\s*<td>(\\d+)</td>")]
    private static partial Regex RowPattern();

    [GeneratedRegex("class=\"big-number\">(\\d+)<")]
    private static partial Regex ActivePattern();

    [GeneratedRegex("href=\"([^\"]*/Reports/NewHires[^\"]*)\"")]
    private static partial Regex HiresLinkPattern();
}
