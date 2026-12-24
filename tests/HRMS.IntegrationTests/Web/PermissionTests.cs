using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Audit;
using HRMS.IntegrationTests.Database;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>Each role opens every kind of protected page: the server must allow exactly what the matrix says.</summary>
[Collection(DatabaseCollection.Name)]
public class PermissionTests(TestDatabase database) : WebTest
{
    private static readonly string[] Pages = ["users", "employees", "edit", "delete", "organization"];

    [DatabaseTheory]
    [InlineData(Roles.SystemAdministrator, "users")]
    [InlineData(Roles.HRManager, "employees", "edit", "delete", "organization")]
    [InlineData(Roles.HROfficer, "employees", "edit")]
    [InlineData(Roles.DepartmentManager, "employees")]
    [InlineData(Roles.Employee, "employees")]
    [InlineData(Roles.Auditor, "employees")]
    public async Task Role_OpensOnlyItsPages(string role, params string[] allowedPages)
    {
        var user = await AddUserAsync(role);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        foreach (var page in Pages)
        {
            var expected = allowedPages.Contains(page) ? HttpStatusCode.OK : HttpStatusCode.Forbidden;
            Assert.Equal((page, expected), (page, (await client.GetAsync($"/test-permissions/{page}")).StatusCode));
        }
    }

    [DatabaseFact]
    public async Task AccountWithoutRole_OpensNothing()
    {
        var user = await AddUserAsync();
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        foreach (var page in Pages)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/test-permissions/{page}")).StatusCode);
        }
    }

    [DatabaseFact]
    public async Task DeniedPage_ExplainsAndIsAudited()
    {
        var user = await AddUserAsync(Roles.Employee);
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);

        var response = await client.GetAsync("/test-permissions/delete");

        Assert.Contains(UserMessages.AccessDenied, await HtmlAsync(response));
        await using var db = database.CreateContext();
        var log = await db.AuditLogs.SingleAsync(l => l.Action == "Auth.AccessDenied" && l.ActorUserId == user.Id);
        Assert.Equal("/test-permissions/delete", log.EntityId);
        Assert.Equal(AuditOutcome.Failure, log.Outcome);
    }
}

/// <summary>One empty page per permission, until the real pages exist.</summary>
[Route("test-permissions")]
public class TestPermissionsController : Controller
{
    [HttpGet("users")]
    [Authorize(Policy = Permissions.ManageUsers)]
    public IActionResult Users() => Ok();

    [HttpGet("employees")]
    [Authorize(Policy = Permissions.ViewEmployees)]
    public IActionResult Employees() => Ok();

    [HttpGet("edit")]
    [Authorize(Policy = Permissions.EditEmployees)]
    public IActionResult Edit() => Ok();

    [HttpGet("delete")]
    [Authorize(Policy = Permissions.DeleteEmployees)]
    public IActionResult Delete() => Ok();

    [HttpGet("organization")]
    [Authorize(Policy = Permissions.ManageOrganization)]
    public IActionResult Organization() => Ok();
}
