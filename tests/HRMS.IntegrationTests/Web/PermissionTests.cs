using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Audit;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>Each role opens every kind of protected page: the server must allow exactly what the matrix says.</summary>
[Collection(DatabaseCollection.Name)]
public class PermissionTests(TestDatabase database) : WebTest
{
    // One real page for each permission. Record 0 does not exist, so an allowed user gets 404 instead of 403.
    private static readonly Dictionary<string, string> Pages = new()
    {
        ["users"] = "/Users",
        ["employees"] = "/Employees/Details/0",
        ["edit"] = "/Employees/Create",
        ["delete"] = "/Employees/Deleted",
        ["organization"] = "/Departments",
        ["attendance"] = "/Attendance/Details/0",
        ["work settings"] = "/WorkSettings",
        ["leave policies"] = "/PublicHolidays",
    };

    [DatabaseTheory]
    [InlineData(Roles.SystemAdministrator, "users", "work settings")]
    [InlineData(Roles.HRManager, "employees", "edit", "delete", "organization", "attendance", "leave policies")]
    [InlineData(Roles.HROfficer, "employees", "edit", "attendance")]
    [InlineData(Roles.DepartmentManager, "employees", "attendance")]
    [InlineData(Roles.Employee, "employees", "attendance")]
    [InlineData(Roles.Auditor, "employees", "attendance")]
    public async Task Role_OpensOnlyItsPages(string role, params string[] allowedPages)
    {
        var user = await AddUserAsync(role);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        foreach (var (page, url) in Pages)
        {
            var isAllowed = (await client.GetAsync(url)).StatusCode is not HttpStatusCode.Forbidden;
            Assert.Equal((page, allowedPages.Contains(page)), (page, isAllowed));
        }
    }

    [DatabaseFact]
    public async Task AccountWithoutRole_OpensNothing()
    {
        var user = await AddUserAsync();
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        foreach (var url in Pages.Values)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        }
    }

    [DatabaseFact]
    public async Task DeniedPage_ExplainsAndIsAudited()
    {
        var user = await AddUserAsync(Roles.Employee);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        var response = await client.GetAsync("/Employees/Deleted");

        Assert.Contains(UserMessages.AccessDenied, await HtmlAsync(response));
        await using var db = database.CreateContext();
        var log = await db.AuditLogs.SingleAsync(l => l.Action == "Auth.AccessDenied" && l.ActorUserId == user.Id);
        Assert.Equal("/Employees/Deleted", log.EntityId);
        Assert.Equal(AuditOutcome.Failure, log.Outcome);
    }
}
