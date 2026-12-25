using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Notifications;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>The attendance list and records, and who may correct whose (UC-16, UC-17).</summary>
[Collection(DatabaseCollection.Name)]
public partial class AttendancePagesTests(TestDatabase database) : WebTest
{
    private static readonly DateOnly Monday = new(2025, 3, 3);

    [DatabaseFact]
    public async Task EachRole_SeesOnlyItsEmployees()
    {
        var (managerClient, manager) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var (employeeClient, employee) = await AddSignedInUserAsync(Roles.Employee);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: manager.Id, firstName: "Maha");
        var own = await AddSessionAsync(await database.AddEmployeeAsync(home, managerId, employee.Id, firstName: "Dana"), "08:00", "17:00");
        var other = await AddSessionAsync(await database.AddEmployeeAsync(home, firstName: "Omar"), "08:00", "17:00");
        var list = $"/Attendance?from=2025-03-03&to=2025-03-03&departmentId={home.DepartmentId}";

        foreach (var client in new[] { await SignedInAsync(Roles.HROfficer), await SignedInAsync(Roles.Auditor) })
        {
            var all = await PageAsync(client, list);
            Assert.Contains("Dana User", all);
            Assert.Contains("Omar User", all);
        }

        var team = await PageAsync(managerClient, list);
        Assert.Contains("<td>Dana User</td>", team);
        Assert.DoesNotContain("Omar User", team);
        Assert.Equal(HttpStatusCode.NotFound, (await managerClient.GetAsync($"/Attendance/Details/{other}")).StatusCode);

        var mine = await PageAsync(employeeClient, list);
        Assert.Contains($"/Attendance/Details/{own}\"", mine);
        Assert.DoesNotContain($"/Attendance/Details/{other}\"", mine);
        Assert.DoesNotContain("Search by number or name", mine);
        Assert.Contains("9 h 00 min", await PageAsync(employeeClient, $"/Attendance/Details/{own}"));
        Assert.Equal(HttpStatusCode.NotFound, (await employeeClient.GetAsync($"/Attendance/Details/{other}")).StatusCode);
    }

    [DatabaseFact]
    public async Task List_FiltersByDateAndState()
    {
        var home = await database.AddHomeAsync();
        var employee = await database.AddEmployeeAsync(home);
        var complete = await AddSessionAsync(employee, "08:00", "12:00");
        var missing = await AddSessionAsync(employee, "13:00", null);
        var client = await SignedInAsync(Roles.HRManager);
        var day = $"/Attendance?departmentId={home.DepartmentId}&from=2025-03-03&to=2025-03-03";

        var onlyMissing = await PageAsync(client, day + "&show=MissingCheckOut");

        Assert.Contains($"/Attendance/Details/{missing}\"", onlyMissing);
        Assert.DoesNotContain($"/Attendance/Details/{complete}\"", onlyMissing);
        Assert.Contains("There are no attendance records", await PageAsync(client, $"/Attendance?departmentId={home.DepartmentId}")); // Only the last days.
    }

    [DatabaseFact]
    public async Task Hr_CorrectsASession_AndTheAuditLogKeepsTheOldValues()
    {
        var id = await AddSessionAsync(await database.AddEmployeeAsync(await database.AddHomeAsync()), "08:05", null);
        var client = await SignedInAsync(Roles.HROfficer);

        var withoutReason = await CorrectAsync(client, id, "08:05", "17:00", "");
        Assert.Contains("Please enter the reason.", await HtmlAsync(withoutReason));

        var saved = await CorrectAsync(client, id, "08:05", "17:00", "Forgot to check out");

        Assert.Equal($"/Attendance/Details/{id}", saved.Headers.Location?.OriginalString);
        var page = await PageAsync(client, $"/Attendance/Details/{id}");
        Assert.Contains(UserMessages.AttendanceCorrected, page);
        Assert.Contains("8 h 55 min", page);
        Assert.Contains("Forgot to check out", page);
        await using var db = database.CreateContext();
        var log = await db.AuditLogs.SingleAsync(l => l.EntityId == id.ToString() && l.Action == "AttendanceSession.Updated");
        Assert.Contains("MissingCheckOut", log.ChangesJson);
        Assert.DoesNotContain("Forgot to check out", log.ChangesJson); // A reason may be private, so it stays on the record.
        Assert.NotNull(log.ActorUserId);
    }

    [DatabaseTheory]
    [InlineData("12:00", "08:00", UserMessages.CheckOutBeforeCheckIn)]
    [InlineData("12:00", "12:00", UserMessages.CheckOutBeforeCheckIn)]
    [InlineData("08:00", "13:01", UserMessages.SessionsOverlap)]
    public async Task WrongTimes_AreRefused(string checkIn, string checkOut, string message)
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var id = await AddSessionAsync(employee, "08:00", "12:00");
        await AddSessionAsync(employee, "13:00", "17:00");

        var response = await CorrectAsync(await SignedInAsync(Roles.HRManager), id, checkIn, checkOut, "Test");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(message, await HtmlAsync(response));
        Assert.Equal(AttendanceStatus.Complete, (await LoadAsync(id)).Status);
    }

    [DatabaseFact]
    public async Task LateFlag_FollowsTheFirstSessionOfTheDay()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var late = await AddSessionAsync(employee, "10:00", "17:00", isLate: true);
        var client = await SignedInAsync(Roles.HRManager);

        // A forgotten morning session: the employee was not late after all.
        var added = await AddAsync(client, employee, Monday, "08:00", "09:30", "Paper sign-in sheet");

        var first = await LoadAsync(IdIn(added));
        Assert.Equal((false, AttendanceSource.HR, AttendanceStatus.Corrected), (first.IsLate, first.Source, first.Status));
        Assert.False((await LoadAsync(late)).IsLate);

        await CorrectAsync(client, first.Id, "08:30", "09:30", "The sheet says 08:30");

        Assert.True((await LoadAsync(first.Id)).IsLate);
    }

    [DatabaseFact]
    public async Task Add_RefusesDatesThatCannotBeRight()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var client = await SignedInAsync(Roles.HRManager);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        Assert.Contains(UserMessages.AttendanceDateInFuture,
            await HtmlAsync(await AddAsync(client, employee, today.AddDays(2), "08:00", "09:00", "Test")));
        Assert.Contains(UserMessages.AttendanceBeforeHireDate,
            await HtmlAsync(await AddAsync(client, employee, TestData.HireDate.AddDays(-1), "08:00", "09:00", "Test")));
        Assert.Contains(UserMessages.AttendanceEmployeeNotAvailable,
            await HtmlAsync(await AddAsync(client, 0, Monday, "08:00", "09:00", "Test")));
    }

    [DatabaseFact]
    public async Task HrUser_IsCorrectedOnlyByTheirDirectManager()
    {
        var (managerClient, manager) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var (officerClient, officer) = await AddSignedInUserAsync(Roles.HROfficer);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: manager.Id);
        var officerId = await database.AddEmployeeAsync(home, managerId, officer.Id);
        var ofOfficer = await AddSessionAsync(officerId, "08:00", null);
        var ofEmployee = await AddSessionAsync(await database.AddEmployeeAsync(home, managerId), "08:00", null);
        var colleague = await SignedInAsync(Roles.HRManager);

        foreach (var client in new[] { officerClient, colleague })
        {
            Assert.DoesNotContain("/Attendance/Correct/", await PageAsync(client, $"/Attendance/Details/{ofOfficer}"));
            Assert.Equal(HttpStatusCode.Forbidden, (await PostCorrectionAsync(client, ofOfficer)).StatusCode);
            Assert.Contains(UserMessages.AttendanceEmployeeNotAvailable,
                await HtmlAsync(await AddAsync(client, officerId, Monday, "06:00", "07:00", "Test")));
        }

        // The manager corrects the HR user, but the other employees of the team belong to HR.
        Assert.Equal(HttpStatusCode.Redirect, (await CorrectAsync(managerClient, ofOfficer, "08:00", "17:00", "Test")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostCorrectionAsync(managerClient, ofEmployee)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await CorrectAsync(officerClient, ofEmployee, "08:00", "17:00", "Test")).StatusCode);
    }

    [DatabaseFact]
    public async Task HrUserWithoutAManager_IsCorrectedByAnotherHrUser()
    {
        var (own, hrManager) = await AddSignedInUserAsync(Roles.HRManager);
        var id = await AddSessionAsync(await database.AddEmployeeAsync(await database.AddHomeAsync(), userId: hrManager.Id), "08:00", null);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostCorrectionAsync(own, id)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect,
            (await CorrectAsync(await SignedInAsync(Roles.HROfficer), id, "08:00", "17:00", "Test")).StatusCode);
    }

    [DatabaseTheory]
    [InlineData(Roles.DepartmentManager)]
    [InlineData(Roles.Employee)]
    [InlineData(Roles.Auditor)]
    public async Task OtherRoles_CannotCorrectOrAdd(string role)
    {
        var (client, user) = await AddSignedInUserAsync(role);
        var home = await database.AddHomeAsync();
        var id = await AddSessionAsync(await database.AddEmployeeAsync(home, userId: user.Id), "08:00", null);

        Assert.DoesNotContain("Add record", await PageAsync(client, "/Attendance"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Attendance/Create")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/Attendance/Correct/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostCorrectionAsync(client, id)).StatusCode);
    }

    [DatabaseFact]
    public async Task SessionInProgress_WaitsForTheCheckOut()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        await using var db = database.CreateContext();
        var companyNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman"));
        var session = AttendanceSession.CheckIn(employee, DateOnly.FromDateTime(companyNow), DateTime.UtcNow, false, false);
        db.AttendanceSessions.Add(session);
        await db.SaveChangesAsync();

        Assert.Equal(HttpStatusCode.Forbidden,
            (await (await SignedInAsync(Roles.HRManager)).GetAsync($"/Attendance/Correct/{session.Id}")).StatusCode);
    }

    [DatabaseFact]
    public async Task OldPage_DoesNotOverwriteANewerCorrection()
    {
        var id = await AddSessionAsync(await database.AddEmployeeAsync(await database.AddHomeAsync()), "08:00", null);
        var client = await SignedInAsync(Roles.HRManager);
        var oldVersion = VersionIn(await client.GetStringAsync($"/Attendance/Correct/{id}"));
        await CorrectAsync(client, id, "08:00", "17:00", "First");

        var second = await PostCorrectionAsync(client, id, oldVersion);

        Assert.Contains(UserMessages.RecordChangedByAnotherUser, await HtmlAsync(second));
        Assert.Equal("First", (await LoadAsync(id)).CorrectionReason);
    }

    [DatabaseFact]
    public async Task TwoAdditionsAtTheSameMoment_DoNotOverlap()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var client = await SignedInAsync(Roles.HRManager);

        var answers = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => AddAsync(client, employee, Monday, "08:00", "12:00", "Test")));

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Redirect);
        Assert.Equal(3, answers.Count(answer => answer.StatusCode == HttpStatusCode.OK));
        await using var db = database.CreateContext();
        Assert.Equal(1, await db.AttendanceSessions.CountAsync(s => s.EmployeeId == employee));
    }

    [DatabaseFact]
    public async Task Notification_OpensTheRecord()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.HROfficer);
        var id = await AddSessionAsync(await database.AddEmployeeAsync(await database.AddHomeAsync()), "08:00", null);
        await using var db = database.CreateContext();
        var notification = Notification.Create(
            user.Id, NotificationType.MissingCheckOut, "Attendance.MissingCheckOut", DateTime.UtcNow, "Sami User", Monday,
            relatedEntity: "AttendanceSession", relatedId: id);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var response = await PostFormAsync(client, "/", $"/Notifications/Open/{notification.Id}", []);

        Assert.Equal($"/Attendance/Details/{id}", response.Headers.Location?.OriginalString);
        Assert.True(await db.Notifications.Where(n => n.Id == notification.Id).Select(n => n.IsRead).SingleAsync());
        var stranger = await SignedInAsync(Roles.HRManager);
        Assert.Equal(HttpStatusCode.NotFound,
            (await PostFormAsync(stranger, "/", $"/Notifications/Open/{notification.Id}", [])).StatusCode);
    }

    /// <summary>A session on that Monday, in Amman time. Without a check-out it is marked as missing.</summary>
    private async Task<int> AddSessionAsync(int employeeId, string checkIn, string? checkOut, bool isLate = false)
    {
        await using var db = database.CreateContext();
        var session = AttendanceSession.CheckIn(employeeId, Monday, Utc(checkIn), isLate, false);
        if (checkOut is null)
        {
            session.MarkMissingCheckOut();
        }
        else
        {
            session.CheckOut(Utc(checkOut));
        }

        db.AttendanceSessions.Add(session);
        await db.SaveChangesAsync();
        return session.Id;

        static DateTime Utc(string time) => DateTime.SpecifyKind(Monday.ToDateTime(TimeOnly.Parse(time)), DateTimeKind.Utc).AddHours(-3);
    }

    private async Task<AttendanceSession> LoadAsync(int id)
    {
        await using var db = database.CreateContext();
        return await db.AttendanceSessions.SingleAsync(s => s.Id == id);
    }

    private static async Task<HttpResponseMessage> CorrectAsync(HttpClient client, int id, string checkIn, string checkOut, string reason)
    {
        var url = $"/Attendance/Correct/{id}";
        var version = VersionIn(await client.GetStringAsync(url));
        return await PostFormAsync(client, url, url, Fields(checkIn, checkOut, reason, version));
    }

    /// <summary>Sends the form without opening it first, as someone would who knows the address.</summary>
    private static Task<HttpResponseMessage> PostCorrectionAsync(HttpClient client, int id, string rowVersion = "") =>
        PostFormAsync(client, "/Account/ChangePassword", $"/Attendance/Correct/{id}", Fields("08:00", "17:00", "Test", rowVersion));

    private static Task<HttpResponseMessage> AddAsync(
        HttpClient client, int employeeId, DateOnly date, string checkIn, string checkOut, string reason)
    {
        var fields = Fields(checkIn, checkOut, reason, "");
        fields["EmployeeId"] = employeeId.ToString();
        fields["WorkDate"] = date.ToString("yyyy-MM-dd");
        return PostFormAsync(client, "/Account/ChangePassword", "/Attendance/Create", fields);
    }

    private static Dictionary<string, string> Fields(string checkIn, string checkOut, string reason, string rowVersion) => new()
    {
        ["CheckIn"] = checkIn,
        ["CheckOut"] = checkOut,
        ["Reason"] = reason,
        ["RowVersion"] = rowVersion,
    };

    private static int IdIn(HttpResponseMessage response) => int.Parse(response.Headers.Location!.OriginalString.Split('/')[^1]);

    private static async Task<string> PageAsync(HttpClient client, string url) => await HtmlAsync(await client.GetAsync(url));

    private static string VersionIn(string html) => WebUtility.HtmlDecode(RowVersionPattern().Match(html).Groups[1].Value);

    [GeneratedRegex("name=\"RowVersion\" value=\"([^\"]+)\"")]
    private static partial Regex RowVersionPattern();
}
