using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The numbers of the dashboard: what is counted, and whose employees.</summary>
[Collection(DatabaseCollection.Name)]
public partial class DashboardTests(TestDatabase database) : WebTest
{
    [DatabaseTheory]
    [InlineData(Roles.HRManager, HttpStatusCode.OK)]
    [InlineData(Roles.HROfficer, HttpStatusCode.OK)]
    [InlineData(Roles.DepartmentManager, HttpStatusCode.OK)]
    [InlineData(Roles.Auditor, HttpStatusCode.OK)]
    [InlineData(Roles.Employee, HttpStatusCode.Forbidden)]
    [InlineData(Roles.SystemAdministrator, HttpStatusCode.Forbidden)]
    public async Task OnlyTheRolesWithReports_OpenIt(string role, HttpStatusCode expected)
    {
        Assert.Equal(expected, (await (await SignedInAsync(role)).GetAsync("/Dashboard")).StatusCode);
    }

    [DatabaseFact]
    public async Task Manager_SeesTheNumbersOfTheirTeam_WithoutThemselvesOrOthers()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var name = $"Team {TestData.UniqueCode()}";
        var home = await database.AddHomeAsync(name);
        var other = await database.AddHomeAsync("Another department");
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        await database.AddEmployeeAsync(home, managerId);
        await database.AddEmployeeAsync(home, managerId);
        await database.AddEmployeeAsync(other, managerId, status: EmploymentStatus.Probation);
        await database.AddEmployeeAsync(home, managerId, status: EmploymentStatus.Suspended);
        await EndServiceAsync(await database.AddEmployeeAsync(home, managerId));
        await DeleteAsync(await database.AddEmployeeAsync(home, managerId));
        await database.AddEmployeeAsync(home); // Same department, but reports to nobody.

        var html = await HtmlAsync(await client.GetAsync("/Dashboard"));

        Assert.Contains("Employees who report to you", html);
        Assert.Equal(3, BigNumbers(html)[0]);
        Assert.Contains("2 active and 1 on probation", html);
        Assert.Equal(
            [("Active", 2), ("Probation", 1), ("Suspended", 1), ("Terminated", 1), (name, 2), ("Another department", 1)],
            Bars(html));
    }

    [DatabaseFact]
    public async Task Manager_WithoutATeam_SeesZeros()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        await database.AddEmployeeAsync(await database.AddHomeAsync(), userId: user.Id);

        var html = await HtmlAsync(await client.GetAsync("/Dashboard"));

        Assert.Equal([0, 0], BigNumbers(html));
        Assert.Contains("There are no active employees.", html);
    }

    [DatabaseFact]
    public async Task Hr_SeesTheWholeCompany_AndTheDepartmentsAddUp()
    {
        var name = $"Company {TestData.UniqueCode()}";
        var home = await database.AddHomeAsync(name);
        await database.AddEmployeeAsync(home);
        await database.AddEmployeeAsync(home, status: EmploymentStatus.Probation);
        await database.AddEmployeeAsync(home, status: EmploymentStatus.Suspended);

        var html = await HtmlAsync(await (await SignedInAsync(Roles.HRManager)).GetAsync("/Dashboard"));

        await using var db = database.CreateContext();
        var active = await db.Employees.CountAsync(e =>
            e.EmploymentStatus == EmploymentStatus.Active || e.EmploymentStatus == EmploymentStatus.Probation);
        var bars = Bars(html);
        Assert.Contains("All employees", html);
        Assert.Contains((name, 2), bars);
        Assert.Equal(active, BigNumbers(html)[0]);
        Assert.Equal(active, bars.Skip(Enum.GetValues<EmploymentStatus>().Length).Sum(bar => bar.Value));
    }

    [DatabaseTheory]
    [InlineData("?from=2031-03-10&to=2031-03-20", 3, "Hired from 10 to 20 Mar 2031")] // Both days count, and who left later.
    [InlineData("?from=2031-03-20&to=2031-03-10", 3, "Hired from 10 to 20 Mar 2031")] // The wrong way round.
    [InlineData("?from=2031-03-11&to=2031-03-19", 1, "Hired from 11 to 19 Mar 2031")]
    [InlineData("?to=2031-03-15", 3, "Hired from 1 to 15 Mar 2031")] // From the start of that month.
    [InlineData("?from=2031-03-21&to=2031-03-21", 0, "Hired on 21 Mar 2031")]
    public async Task NewHires_AreCountedByHireDateInThePeriod(string period, int expected, string text)
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        await database.AddEmployeeAsync(home, managerId, hireDate: new DateOnly(2031, 3, 9));
        await database.AddEmployeeAsync(home, managerId, hireDate: new DateOnly(2031, 3, 10));
        await EndServiceAsync(await database.AddEmployeeAsync(home, managerId, hireDate: new DateOnly(2031, 3, 15)));
        await database.AddEmployeeAsync(home, managerId, hireDate: new DateOnly(2031, 3, 20));

        var html = await HtmlAsync(await client.GetAsync($"/Dashboard{period}"));

        Assert.Equal(expected, BigNumbers(html)[1]);
        Assert.Contains(text, html);
    }

    private async Task EndServiceAsync(int employeeId)
    {
        await using var db = database.CreateContext();
        var employee = await db.Employees.Include(e => e.History).SingleAsync(e => e.Id == employeeId);
        employee.Terminate(employee.HireDate.AddDays(30), TerminationReason.Resignation, "Test");
        await db.SaveChangesAsync();
    }

    private async Task DeleteAsync(int employeeId)
    {
        await using var db = database.CreateContext();
        db.Employees.Remove(await db.Employees.SingleAsync(e => e.Id == employeeId));
        await db.SaveChangesAsync();
    }

    private static List<int> BigNumbers(string html) =>
        [.. BigNumberPattern().Matches(html).Select(match => int.Parse(match.Groups[1].Value))];

    private static List<(string Label, int Value)> Bars(string html) =>
        [.. BarPattern().Matches(html).Select(match => (match.Groups[1].Value, int.Parse(match.Groups[2].Value)))];

    [GeneratedRegex("class=\"big-number\">(\\d+)<")]
    private static partial Regex BigNumberPattern();

    [GeneratedRegex("<dt>([^<]+)</dt>\\s*<dd>\\s*<svg.*?</svg>\\s*(\\d+)", RegexOptions.Singleline)]
    private static partial Regex BarPattern();
}
