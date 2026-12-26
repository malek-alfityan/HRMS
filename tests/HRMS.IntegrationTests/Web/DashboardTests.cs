using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Employees;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>The numbers of the dashboard: what is counted, and whose employees.</summary>
[Collection(DatabaseCollection.Name)]
public partial class DashboardTests(TestDatabase database) : WebTest
{
    /// <summary>The first day of a working week without holidays: Sunday to Thursday.</summary>
    private static readonly DateOnly Sunday = new(2026, 6, 7);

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
        await database.EndServiceAsync(await database.AddEmployeeAsync(home, managerId));
        await database.DeleteEmployeeAsync(await database.AddEmployeeAsync(home, managerId));
        await database.AddEmployeeAsync(home); // Same department, but reports to nobody.

        var html = await HtmlAsync(await client.GetAsync("/Dashboard"));

        Assert.Contains("Employees who report to you", html);
        Assert.Equal(3, BigNumbers(html)[0]);
        Assert.Contains("2 active, 1 probation", html);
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

        Assert.Equal([0, 0, 0, 0, 0], BigNumbers(html));
        Assert.All(Attendance(html).Values, value => Assert.Equal("0", value));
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

    [DatabaseFact]
    public async Task OnLeave_AndSuspended_AreSeparateNumbers()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        var today = Services.GetRequiredService<CompanyClock>().Today;
        await AddMemberAsync(EmploymentStatus.Active, today.AddDays(-1), today);
        await AddMemberAsync(EmploymentStatus.Probation, today, today.AddDays(1));
        await AddMemberAsync(EmploymentStatus.Active, today.AddDays(1), today.AddDays(1)); // Starts tomorrow.
        await AddMemberAsync(EmploymentStatus.Active, today, today, isApproved: false);
        await AddMemberAsync(EmploymentStatus.Suspended, today, today); // Only with the suspended.

        var numbers = BigNumbers(await HtmlAsync(await client.GetAsync("/Dashboard")));

        Assert.Equal([4, 2, 1], numbers.Take(3));

        async Task AddMemberAsync(EmploymentStatus status, DateOnly start, DateOnly end, bool isApproved = true) =>
            await database.AddLeaveAsync(
                await database.AddEmployeeAsync(home, managerId, status: status), start, end, isApproved);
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
        await database.EndServiceAsync(await database.AddEmployeeAsync(home, managerId, hireDate: new DateOnly(2031, 3, 15)));
        await database.AddEmployeeAsync(home, managerId, hireDate: new DateOnly(2031, 3, 20));

        var html = await HtmlAsync(await client.GetAsync($"/Dashboard{period}"));

        Assert.Equal(expected, BigNumbers(html)[4]);
        Assert.Contains(text, html);
    }

    [DatabaseFact]
    public async Task Attendance_AddsUpTheDaysAndHoursOfTheTeam()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        var employee = await AddMemberAsync();
        await AddSessionAsync(employee, Sunday, "08:30:00", "12:00:00", isLate: true);
        await AddSessionAsync(employee, Sunday, "13:00:00", "17:00:00"); // The same day counts once.
        await AddSessionAsync(employee, Sunday.AddDays(1), "08:00:50", "12:10:10"); // On the screen 08:00 to 12:10.
        await AddSessionAsync(employee, Sunday.AddDays(2), "08:00:00", checkOut: null);
        await database.AddLeaveAsync(employee, Sunday.AddDays(2), Sunday.AddDays(3), isApproved: true); // They came on the first day.
        await database.AddLeaveAsync(employee, Sunday.AddDays(4), Sunday.AddDays(4), isApproved: false); // Absent.
        await AddSessionAsync(employee, Sunday.AddDays(5), "10:00:00", "12:00:00"); // Friday: only the hours.

        var html = await HtmlAsync(await client.GetAsync($"/Dashboard?from={Sunday:yyyy-MM-dd}&to={Sunday.AddDays(6):yyyy-MM-dd}"));

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["Days present"] = "3",
                ["Days late"] = "1",
                ["Days absent"] = "1",
                ["Days on leave"] = "1",
                ["Days suspended"] = "0",
                ["Hours worked"] = "13.7", // 3:30, 4:00, 4:10 and 2:00.
            },
            Attendance(html));
        Assert.Contains("1 record without a check-out is not in the hours.", html);

        async Task<int> AddMemberAsync()
        {
            var id = await database.AddEmployeeAsync(home, managerId, (await AddUserAsync()).Id);
            await AddedOnAsync(id, TestData.HireDate);
            return id;
        }
    }

    [DatabaseFact]
    public async Task Absence_CountsOnlyTheDaysSomeoneHadToWork()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        var week = $"?from={Sunday:yyyy-MM-dd}&to={Sunday.AddDays(6):yyyy-MM-dd}";

        var member = await AddMemberAsync();
        await ExpectAsync(5, week); // Without Friday and Saturday.
        await database.DeleteEmployeeAsync(member);

        await database.AddEmployeeAsync(home, managerId); // Without an account.
        await ExpectAsync(0, week);

        await AddMemberAsync(hireDate: Sunday.AddDays(3)); // Wednesday and Thursday.
        await ExpectAsync(2, week);

        await AddMemberAsync(addedOn: Sunday.AddDays(3)); // Thursday.
        await ExpectAsync(3, week);

        var left = await AddMemberAsync(); // Sunday and Monday.
        await using (var db = database.CreateContext())
        {
            (await db.Employees.Include(e => e.History).SingleAsync(e => e.Id == left))
                .Terminate(Sunday.AddDays(1), TerminationReason.Retirement);
            await db.SaveChangesAsync();
        }

        await ExpectAsync(5, week);

        var suspended = await AddMemberAsync(); // Sunday, and Wednesday and Thursday after the return.
        await using (var db = database.CreateContext())
        {
            var employee = await db.Employees.SingleAsync(e => e.Id == suspended);
            employee.Suspend("Test", Sunday.AddDays(1));
            employee.Activate(Sunday.AddDays(3));
            await db.SaveChangesAsync();
        }

        await ExpectAsync(8, week);
        Assert.Equal("2", Attendance(await HtmlAsync(await client.GetAsync($"/Dashboard{week}")))["Days suspended"]);

        // A day of approved leave inside the suspension counts as suspended, not twice.
        await database.AddLeaveAsync(suspended, Sunday.AddDays(2), Sunday.AddDays(2), isApproved: true);
        var totals = Attendance(await HtmlAsync(await client.GetAsync($"/Dashboard{week}")));
        Assert.Equal(("2", "0"), (totals["Days suspended"], totals["Days on leave"]));

        var today = Services.GetRequiredService<CompanyClock>().Today;
        await ExpectAsync(0, $"?from={today:yyyy-MM-dd}&to={today.AddDays(30):yyyy-MM-dd}"); // They can still come.

        async Task<int> AddMemberAsync(DateOnly? hireDate = null, DateOnly? addedOn = null)
        {
            var id = await database.AddEmployeeAsync(home, managerId, (await AddUserAsync()).Id, hireDate: hireDate);
            await AddedOnAsync(id, addedOn ?? TestData.HireDate);
            return id;
        }

        async Task ExpectAsync(int days, string period) =>
            Assert.Equal($"{days}", Attendance(await HtmlAsync(await client.GetAsync($"/Dashboard{period}")))["Days absent"]);
    }

    [DatabaseFact]
    public async Task PendingLeave_IsWithTheManager_OrWithHr()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id);
        var employee = await database.AddEmployeeAsync(home, managerId);
        await database.AddLeaveAsync(employee, Sunday, Sunday, isApproved: false, hasManager: true);
        await database.AddLeaveAsync(employee, Sunday.AddDays(1), Sunday.AddDays(1), isApproved: false);
        await database.AddLeaveAsync(employee, Sunday.AddDays(2), Sunday.AddDays(2), isApproved: true);
        await database.AddLeaveAsync(managerId, Sunday, Sunday, isApproved: false); // The manager's own request.

        var html = await HtmlAsync(await client.GetAsync("/Dashboard"));

        Assert.Equal(2, BigNumbers(html)[3]);
        Assert.Contains("1 manager, 1 HR", html);

        // A manager without an account cannot decide, so HR does.
        var hr = await SignedInAsync(Roles.HRManager);
        var before = await WithHrAsync();
        var withoutAccount = await database.AddEmployeeAsync(home);
        await database.AddLeaveAsync(
            await database.AddEmployeeAsync(home, withoutAccount), Sunday, Sunday, isApproved: false, hasManager: true);
        Assert.Equal(before + 1, await WithHrAsync());

        async Task<int> WithHrAsync() =>
            int.Parse(WithHrPattern().Match(await HtmlAsync(await hr.GetAsync("/Dashboard"))).Groups[1].Value);
    }

    private async Task AddedOnAsync(int employeeId, DateOnly date)
    {
        await using var db = database.CreateContext();
        var time = date.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc);
        await db.Employees.Where(e => e.Id == employeeId)
            .ExecuteUpdateAsync(set => set.SetProperty(e => e.CreatedAtUtc, time));
    }

    private async Task AddSessionAsync(int employeeId, DateOnly date, string checkIn, string? checkOut, bool isLate = false)
    {
        await using var db = database.CreateContext();
        var session = AttendanceSession.CheckIn(employeeId, date, Time(checkIn), isLate, isOutsideWorkHours: false);
        if (checkOut is null)
        {
            session.MarkMissingCheckOut();
        }
        else
        {
            session.CheckOut(Time(checkOut));
        }

        db.AttendanceSessions.Add(session);
        await db.SaveChangesAsync();

        DateTime Time(string time) => date.ToDateTime(TimeOnly.Parse(time, CultureInfo.InvariantCulture), DateTimeKind.Utc);
    }

    private static List<int> BigNumbers(string html) =>
        [.. BigNumberPattern().Matches(html).Select(match => int.Parse(match.Groups[1].Value))];

    private static List<(string Label, int Value)> Bars(string html) =>
        [.. BarPattern().Matches(html).Select(match => (match.Groups[1].Value, int.Parse(match.Groups[2].Value)))];

    private static Dictionary<string, string> Attendance(string html) =>
        AttendancePattern().Matches(html).ToDictionary(match => match.Groups[2].Value, match => match.Groups[1].Value);

    [GeneratedRegex("<li><strong>([^<]+)</strong> ([^<]+)</li>")]
    private static partial Regex AttendancePattern();

    [GeneratedRegex(", (\\d+) HR<")]
    private static partial Regex WithHrPattern();

    [GeneratedRegex("class=\"big-number\">(?:<a[^>]*>)?(\\d+)<")]
    private static partial Regex BigNumberPattern();

    [GeneratedRegex("<dt>([^<]+)</dt>\\s*<dd>\\s*<svg.*?</svg>\\s*(\\d+)", RegexOptions.Singleline)]
    private static partial Regex BarPattern();
}
