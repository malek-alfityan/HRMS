using System.Net;
using System.Text;
using System.Text.RegularExpressions;

using HRMS.Application.Identity.Contracts;
using HRMS.IntegrationTests.Database;
using HRMS.Web.Models;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The CSV files of the reports: the same rows as the report, safe to open in Excel, and written to the audit log.</summary>
[Collection(DatabaseCollection.Name)]
public partial class ReportExportTests(TestDatabase database) : WebTest
{
    [Fact]
    public void Cells_AreSafeForExcel()
    {
        var file = CsvFile.Create<object?>(
            ["plain", "=1+1", "+1", "-1", "@SUM(A1)", "a,b", "say \"hi\"", "two\nlines", "=A1,B1", "ليث", null, -3, 7.5, new DateOnly(2027, 1, 9)],
            [new("Title", value => value)]);

        Assert.Equal(Encoding.UTF8.GetPreamble(), file[..3]);
        Assert.Equal(
            "Title\r\nplain\r\n'=1+1\r\n'+1\r\n'-1\r\n'@SUM(A1)\r\n\"a,b\"\r\n\"say \"\"hi\"\"\"\r\n\"two\nlines\"\r\n\"'=A1,B1\"\r\nليث\r\n\r\n-3\r\n7.5\r\n2027-01-09\r\n",
            Encoding.UTF8.GetString(file[3..]));
    }

    [DatabaseTheory]
    [InlineData("Directory", "Number,Name,Department,Position,Manager,Work email,Type,Status,On leave today")]
    [InlineData("ByPosition", "Department,Position,Active,Probation,Total")]
    [InlineData("NewHires?from=2026-12-01&to=2026-12-26", "Number,Name,Department,Position,Hire date,Status now")]
    [InlineData("Attendance?from=2026-12-01&to=2026-12-26", "Number,Name,Department,Present,Late,Absent,On leave,Suspended,No check-out,Hours missing")]
    [InlineData("Attendance?from=2026-12-01&to=2026-12-01", "Number,Name,Department,Present,Late,Absent,On leave,Suspended,No check-out,Hours worked")]
    [InlineData("LeaveRequests?from=2026-12-01&to=2026-12-26", "Employee,Type,First day,Last day,Days,Submitted,Decided by,Decided on,Status")]
    [InlineData("LeaveSummary?group=Department", "Department,Requests,Approved,Rejected,Pending,Cancelled,Approval rate %,Days approved")]
    public async Task EveryReport_HasAButton_ThatDownloadsItsColumns(string report, string titles)
    {
        var client = await SignedInAsync(Roles.HRManager);
        var response = await client.GetAsync(await ExportAddressAsync(client, $"/Reports/{report}"));

        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(".csv", response.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal(titles, Lines(await response.Content.ReadAsByteArrayAsync())[0]);
    }

    [DatabaseFact]
    public async Task File_HasEveryRowOfTheFilters_InTheChosenOrder()
    {
        var home = await database.AddHomeAsync();
        for (var number = 0; number < 21; number++)
        {
            await database.AddEmployeeAsync(home, firstName: $"Person{number:00}");
        }

        await database.AddEmployeeAsync(await database.AddHomeAsync(), firstName: "Other");
        var client = await SignedInAsync(Roles.HRManager);
        var address = await ExportAddressAsync(client, $"/Reports/Directory?departmentId={home.DepartmentId}&sort=Name&descending=true&page=2");
        Assert.DoesNotContain("page=", address);

        var rows = Lines(await client.GetByteArrayAsync(address)).Skip(1).ToList();
        Assert.Equal(21, rows.Count);
        Assert.Contains(",Person20 User,", rows[0]);
        Assert.Contains(",Person00 User,", rows[^1]);
    }

    [DatabaseFact]
    public async Task Manager_DownloadsOnlyTheTeam_AndTheAuditLogKnows()
    {
        var home = await database.AddHomeAsync();
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var managerId = await database.AddEmployeeAsync(home, userId: user.Id, firstName: "Boss");
        await database.AddEmployeeAsync(home, managerId, firstName: "Ann");
        await database.AddEmployeeAsync(home, firstName: "Stranger");

        var rows = Lines(await client.GetByteArrayAsync("/Reports/Directory?export=true")).Skip(1);
        Assert.Contains("Ann User", Assert.Single(rows));

        await using var db = database.CreateContext();
        var entry = await db.AuditLogs.SingleAsync(log => log.ActorUserId == user.Id && log.Action == "Report.Exported");
        Assert.Equal("Employee directory", entry.EntityId);

        var page = await HtmlAsync(await (await SignedInAsync(Roles.HRManager)).GetAsync($"/AuditLog/Details/{entry.Id}"));
        Assert.Contains("<h1>Report exported</h1>", page);
        Assert.Contains("Employee directory", page);
        Assert.Contains("Boss User", page);
    }

    [DatabaseFact]
    public async Task HrOfficer_CannotDownloadTheLeaveReports()
    {
        var client = await SignedInAsync(Roles.HROfficer);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Reports/LeaveRequests?export=true")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Reports/LeaveSummary?export=true")).StatusCode);
    }

    private static async Task<string> ExportAddressAsync(HttpClient client, string report) =>
        ExportPattern().Match(await HtmlAsync(await client.GetAsync(report))).Groups[1].Value;

    private static string[] Lines(byte[] file) =>
        Encoding.UTF8.GetString(file).TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex("href=\"([^\"]+export=true&language=en)\"")]
    private static partial Regex ExportPattern();
}
