using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Domain.Employees;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The attendance summary: one row for each employee, with the numbers of the dashboard.</summary>
[Collection(DatabaseCollection.Name)]
public partial class AttendanceReportTests(TestDatabase database) : WebTest
{
    /// <summary>The first day of a working week without holidays: Sunday to Thursday.</summary>
    private static readonly DateOnly Sunday = new(2026, 6, 7);

    private static readonly string Week = $"from={Sunday:yyyy-MM-dd}&to={Sunday.AddDays(6):yyyy-MM-dd}";

    [DatabaseTheory]
    [InlineData(Roles.HRManager, HttpStatusCode.OK)]
    [InlineData(Roles.HROfficer, HttpStatusCode.OK)]
    [InlineData(Roles.DepartmentManager, HttpStatusCode.OK)]
    [InlineData(Roles.Auditor, HttpStatusCode.OK)]
    [InlineData(Roles.Employee, HttpStatusCode.Forbidden)]
    [InlineData(Roles.SystemAdministrator, HttpStatusCode.Forbidden)]
    public async Task OnlyTheRolesWithReports_OpenIt(string role, HttpStatusCode expected)
    {
        Assert.Equal(expected, (await (await SignedInAsync(role)).GetAsync("/Reports/Attendance")).StatusCode);
    }

    [DatabaseFact]
    public async Task ShowsEachEmployee_AndTheTotalOfTheDashboard()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var other = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);

        // 9 hours on Sunday, 7 on Monday, 10 on Tuesday, no check-out on Wednesday, absent on Thursday.
        var worker = await AddAsync("Worker");
        await database.AddSessionAsync(worker, Sunday, "08:00:00", "17:00:00");
        await database.AddSessionAsync(worker, Sunday.AddDays(1), "10:00:00", "17:00:00", isLate: true);
        await database.AddSessionAsync(worker, Sunday.AddDays(2), "08:00:00", "18:00:00"); // Does not make up for Monday.
        await database.AddSessionAsync(worker, Sunday.AddDays(3), "08:00:00", checkOut: null);

        var away = await AddAsync("Away", place: other);
        await database.AddLeaveAsync(away, Sunday, Sunday.AddDays(4), isApproved: true);

        var part = await AddAsync("Part", type: EmploymentType.PartTime);
        await database.AddSessionAsync(part, Sunday, "08:00:00", "12:00:00"); // Absent on the other four days.

        await database.EndServiceAsync(await AddAsync("Left")); // In January 2025.
        await AddAsync("Later", hireDate: Sunday.AddDays(7));
        await database.AddEmployeeAsync(home, firstName: "Stranger"); // Reports to nobody.

        var html = await HtmlAsync(await client.GetAsync($"/Reports/Attendance?{Week}"));

        Assert.Equal(
            [
                "Away User|0|0|0|5|0|0|0 h 00 min",
                "Part User|1|0|4|0|0|0|Part time",
                "Worker User|4|1|1|0|0|1|11 h 00 min",
                "All 3 employees|5|1|5|5|0|1|11 h 00 min",
            ],
            Rows(html));
        Assert.Contains("4 present, 1 late, 1 absent, 1 without check-out", html);
        Assert.Contains("Hours missing", html);

        var dashboard = await HtmlAsync(await client.GetAsync($"/Dashboard?{Week}"));
        Assert.Equal("5|1|5|5|0|11", string.Join('|', CountPattern().Matches(dashboard).Select(match => match.Groups[1].Value)));
        Assert.Contains($"/Reports/Attendance?{Week}", dashboard);

        // One day shows what was worked on it.
        html = await HtmlAsync(await client.GetAsync($"/Reports/Attendance?from={Sunday:yyyy-MM-dd}&to={Sunday:yyyy-MM-dd}"));
        Assert.Contains("Hours worked", html);
        Assert.Equal(["0 h 00 min", "4 h 00 min", "9 h 00 min", "13 h 00 min"], Rows(html).Select(row => row.Split('|')[^1]));

        Assert.Equal(["Away User", "All 1 employee"], await NamesAsync($"&departmentId={other.DepartmentId}"));
        Assert.Equal(["Part User", "Worker User", "Away User"], (await NamesAsync("&sort=Absent&descending=true")).Take(3));
        Assert.Equal("Worker User", (await NamesAsync("&sort=Hours&descending=true"))[0]);

        async Task<int> AddAsync(
            string name, TestHome? place = null, EmploymentType type = EmploymentType.FullTime, DateOnly? hireDate = null)
        {
            var id = await database.AddEmployeeAsync(
                place ?? home, managerId, (await AddUserAsync()).Id, firstName: name, type: type, hireDate: hireDate);
            await database.AddedOnAsync(id, TestData.HireDate);
            return id;
        }

        async Task<List<string>> NamesAsync(string filters) =>
            [.. Rows(await HtmlAsync(await client.GetAsync($"/Reports/Attendance?{Week}{filters}"))).Select(row => row.Split('|')[0])];
    }

    [DatabaseFact]
    public async Task LeaveAndSuspension_HaveNoMissingHours_AlsoWithACheckIn()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        var away = await database.AddEmployeeAsync(home, managerId, firstName: "Away");
        await database.AddLeaveAsync(away, Sunday, Sunday, isApproved: true);
        await database.AddSessionAsync(away, Sunday, "08:00:00", "10:00:00"); // Came for two hours during the leave.
        var suspended = await database.AddEmployeeAsync(home, managerId, firstName: "Suspended");
        await database.AddSessionAsync(suspended, Sunday, "08:00:00", "11:00:00"); // Suspended in the morning.
        await using (var db = database.CreateContext())
        {
            (await db.Employees.SingleAsync(e => e.Id == suspended)).Suspend("Test", Sunday);
            await db.SaveChangesAsync();
        }

        var rows = Rows(await HtmlAsync(await client.GetAsync($"/Reports/Attendance?{Week}")));

        Assert.Equal(["Away User|1|0|0|0|0|0|0 h 00 min", "Suspended User|1|0|0|0|4|0|0 h 00 min"], rows.Take(2));
    }

    [DatabaseFact]
    public async Task Total_IsOfAllPages()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        for (var i = 0; i < IAttendanceReport.PageSize + 1; i++)
        {
            var id = await database.AddEmployeeAsync(home, managerId, firstName: $"Person{i:00}");
            await database.AddSessionAsync(id, Sunday, "08:00:00", "17:00:00");
        }

        var rows = Rows(await HtmlAsync(await client.GetAsync($"/Reports/Attendance?{Week}&page=2")));

        Assert.Equal(["Person20 User|1|0|0|0|0|0|0 h 00 min", "All 21 employees|21|0|0|0|0|0|0 h 00 min"], rows);
    }

    /// <summary>Name, the six numbers and the hours of each row, as on a wide screen.</summary>
    private static List<string> Rows(string html) =>
        [.. RowPattern().Matches(html).Select(row => string.Join('|', CellPattern().Matches(row.Value).Select(cell => cell.Groups[1].Value.Trim())))];

    [GeneratedRegex("<tr>\\s*<td class=\"stacked-title\">.*?</tr>", RegexOptions.Singleline)]
    private static partial Regex RowPattern();

    [GeneratedRegex("<td class=\"(?:stacked-title|wide-only text-end|stacked-status[^\"]*)\">(?:<a [^>]*>)?\\s*([^<]+)")]
    private static partial Regex CellPattern();

    [GeneratedRegex("<li><strong>([^<]+)</strong>")]
    private static partial Regex CountPattern();
}
