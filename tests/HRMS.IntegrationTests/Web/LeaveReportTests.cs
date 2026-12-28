using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Identity.Contracts;
using HRMS.Application.Reporting;
using HRMS.Domain.LeaveManagement;
using HRMS.IntegrationTests.Database;

namespace HRMS.IntegrationTests.Web;

/// <summary>The two reports about leave: who opens them, what they count, and that they agree.</summary>
[Collection(DatabaseCollection.Name)]
public partial class LeaveReportTests(TestDatabase database) : WebTest
{
    private const string Period = "from=2026-06-01&to=2026-06-30";

    private static readonly DateOnly LeaveDay = new(2026, 8, 2);

    [DatabaseTheory]
    [InlineData(Roles.HRManager, HttpStatusCode.OK)]
    [InlineData(Roles.DepartmentManager, HttpStatusCode.OK)]
    [InlineData(Roles.Auditor, HttpStatusCode.OK)]
    [InlineData(Roles.HROfficer, HttpStatusCode.Forbidden)]
    [InlineData(Roles.Employee, HttpStatusCode.Forbidden)]
    [InlineData(Roles.SystemAdministrator, HttpStatusCode.Forbidden)]
    public async Task OnlyTheRolesWithLeaveReports_OpenThem(string role, HttpStatusCode expected)
    {
        var client = await SignedInAsync(role);

        Assert.Equal(expected, (await client.GetAsync("/Reports/LeaveRequests")).StatusCode);
        Assert.Equal(expected, (await client.GetAsync("/Reports/LeaveSummary")).StatusCode);
    }

    [DatabaseFact]
    public async Task ReportsPage_ShowsTheLeaveReports_OnlyToThoseWhoMayOpenThem()
    {
        Assert.Contains("/Reports/LeaveRequests", await (await SignedInAsync(Roles.HRManager)).GetStringAsync("/Reports"));
        Assert.DoesNotContain("/Reports/LeaveRequests", await (await SignedInAsync(Roles.HROfficer)).GetStringAsync("/Reports"));
    }

    [DatabaseFact]
    public async Task BothReports_ShowTheRequestsOfTheTeam_AndAgree()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var (home, other) = (await database.AddHomeAsync("Alpha unit"), await database.AddHomeAsync("Beta unit"));
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id, firstName: "Boss");
        var approver = await database.AddEmployeeAsync(home, firstName: "Decider");
        var (annual, sick) = (await AddTypeAsync("Annual"), await AddTypeAsync("Sick"));
        var ann = await database.AddEmployeeAsync(home, managerId, firstName: "Ann");
        var ben = await database.AddEmployeeAsync(other, managerId, firstName: "Ben");
        var stranger = await database.AddEmployeeAsync(home, firstName: "Stranger");

        await AddAsync(ann, annual, "2026-05-31T21:00:00Z", LeaveRequestStatus.Approved, days: 3); // 1 June in Amman.
        await AddAsync(ann, annual, "2026-06-10T08:00:00Z", LeaveRequestStatus.Rejected);
        await AddAsync(ann, sick, "2026-06-11T08:00:00Z", LeaveRequestStatus.PendingHr);
        await AddAsync(ben, annual, "2026-06-12T08:00:00Z", LeaveRequestStatus.Approved, days: 2);
        await AddAsync(ben, sick, "2026-06-30T20:59:00Z", LeaveRequestStatus.Cancelled);
        await AddAsync(ben, sick, "2026-06-30T21:00:00Z", LeaveRequestStatus.Approved); // Already July in Amman.
        await AddAsync(managerId, annual, "2026-06-12T08:00:00Z", LeaveRequestStatus.Approved); // Not of the team.
        await AddAsync(stranger, annual, "2026-06-12T08:00:00Z", LeaveRequestStatus.Approved);

        var list = await HtmlAsync(await client.GetAsync($"/Reports/LeaveRequests?{Period}"));
        Assert.Contains("5 requests submitted from 01/06/2026 to 30/06/2026", list);
        Assert.Equal(["Ben", "Ben", "Ann", "Ann", "Ann"], Names(list)); // Newest first.
        Assert.Equal(3, DeciderPattern().Count(list)); // Not for the pending and the cancelled request.
        Assert.DoesNotContain("Private reason", list);
        Assert.Equal(["Ann", "Ann", "Ann", "Ben", "Ben"], Names(await GetAsync("LeaveRequests", "&sort=Employee&descending=false")));
        Assert.Equal(["Ann"], Names(await GetAsync("LeaveRequests", "&status=Pending")));
        Assert.Equal(["Ben"], Names(await GetAsync("LeaveRequests", $"&leaveTypeId={annual}&departmentId={other.DepartmentId}")));

        // Requests, approved, rejected, pending, cancelled, rate and days.
        var byType = await GetAsync("LeaveSummary", "");
        Assert.Equal(
            [
                "Annual|3|2|1|0|0|67%|5",
                "Sick|2|0|0|1|1|None|0",
                "All leave types|5|2|1|1|1|67%|5",
            ],
            Rows(byType));
        var byDepartment = await GetAsync("LeaveSummary", "&group=Department");
        Assert.Equal(
            [
                "Alpha unit|3|1|1|1|0|50%|3",
                "Beta unit|2|1|0|0|1|100%|2",
                "All departments|5|2|1|1|1|67%|5",
            ],
            Rows(byDepartment));

        // Every number opens as many requests as it says.
        var links = CountLinkPattern().Matches(byType + byDepartment);
        Assert.Equal(23, links.Count);
        foreach (Match link in links)
        {
            var html = await HtmlAsync(await client.GetAsync(WebUtility.HtmlDecode(link.Groups[1].Value)));
            Assert.Equal(int.Parse(link.Groups[2].Value), Names(html).Count);
        }

        Task<string> GetAsync(string page, string filters) => ReadAsync(client, $"/Reports/{page}?{Period}{filters}");

        async Task AddAsync(int employee, int type, string submitted, LeaveRequestStatus status, int days = 1)
        {
            var time = DateTimeOffset.Parse(submitted).UtcDateTime;
            var request = LeaveRequest.Submit(
                employee, type, LeaveDay, LeaveDay.AddDays(days - 1), days, "Private reason", time, hasDirectManager: false);
            switch (status)
            {
                case LeaveRequestStatus.Approved:
                    request.ApproveByHr(approver, null, time);
                    break;
                case LeaveRequestStatus.Rejected:
                    request.RejectByHr(approver, "Private reason", time);
                    break;
                case LeaveRequestStatus.Cancelled:
                    request.Cancel();
                    break;
            }

            await using var db = database.CreateContext();
            db.LeaveRequests.Add(request);
            await db.SaveChangesAsync();
        }
    }

    [DatabaseTheory]
    [InlineData("?from=0001-01-01&to=9999-12-31")]
    [InlineData("?from=2021-03-26&to=2021-03-25")] // 00:00 did not exist in Amman on that day.
    public async Task AnyPeriod_IsAccepted(string period)
    {
        var client = await SignedInAsync(Roles.HRManager);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/Reports/LeaveRequests{period}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/Reports/LeaveSummary{period}")).StatusCode);
    }

    private async Task<int> AddTypeAsync(string name)
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create($"{name} {TestData.UniqueCode()}", null, true, false, 0, false);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        return type.Id;
    }

    private static async Task<string> ReadAsync(HttpClient client, string url) => await HtmlAsync(await client.GetAsync(url));

    private static List<string> Names(string html) =>
        [.. NamePattern().Matches(html).Select(match => match.Groups[1].Value)];

    /// <summary>The cells of each row as on a wide screen; the unique part of a leave type is left out.</summary>
    private static List<string> Rows(string html) =>
        [
            .. RowPattern().Matches(html).Select(row => string.Join('|', CellPattern().Matches(row.Value)
                .Select(cell => UniquePartPattern().Replace(cell.Groups[1].Value.Trim(), "")))),
        ];

    [GeneratedRegex("class=\"stacked-title\"><a [^>]*>(\\S+) User</a>")]
    private static partial Regex NamePattern();

    [GeneratedRegex("Decider User\\s*<small")]
    private static partial Regex DeciderPattern();

    [GeneratedRegex("<tr>\\s*<td class=\"stacked-title\">.*?</tr>", RegexOptions.Singleline)]
    private static partial Regex RowPattern();

    [GeneratedRegex("<td class=\"(?:stacked-title|wide-only text-end|stacked-status text-end)\">\\s*(?:<a [^>]*>)?([^<]+)")]
    private static partial Regex CellPattern();

    [GeneratedRegex(" T[0-9A-F]{11}$")]
    private static partial Regex UniquePartPattern();

    [GeneratedRegex("<a href=\"([^\"]+)\" aria-label=\"[^\"]*open the list\">(\\d+)</a>")]
    private static partial Regex CountLinkPattern();
}
