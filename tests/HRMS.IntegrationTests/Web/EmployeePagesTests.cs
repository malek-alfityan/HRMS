using System.Net;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;
using HRMS.IntegrationTests.Database;
using HRMS.Web.Models;

namespace HRMS.IntegrationTests.Web;

/// <summary>The employee list, the profile page and My profile.</summary>
[Collection(DatabaseCollection.Name)]
public class EmployeePagesTests(TestDatabase database) : WebTest
{
    [DatabaseFact]
    public async Task List_KeepsTheSearchInItsLinks()
    {
        var client = await SignedInAsync(await AddUserAsync(Roles.HROfficer));
        var departmentId = await AddDepartmentWithEmployeesAsync(count: 11);

        var html = await HtmlAsync(await client.GetAsync($"/Employees?search=Test&departmentId={departmentId}&sort=Name"));

        Assert.Contains("11 employees found", html);
        Assert.Contains("Showing 1 to 10 of 11 employees", html);
        Assert.Contains($"href=\"/Employees?search=Test&departmentId={departmentId}&sort=Name&page=2\"", html); // Next page.
        Assert.Contains($"href=\"/Employees?search=Test&departmentId={departmentId}&sort=Name&descending=true\"", html); // Reverse.
        Assert.Contains("aria-sort=\"ascending\"", html);
    }

    [DatabaseFact]
    public async Task List_IgnoresValuesItDoesNotKnow()
    {
        var client = await SignedInAsync(await AddUserAsync(Roles.HRManager));

        var response = await client.GetAsync("/Employees?sort=Password&status=x&page=abc&departmentId=x");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [DatabaseFact]
    public async Task DepartmentPage_LinksToItsEmployees()
    {
        var client = await SignedInAsync(await AddUserAsync(Roles.HRManager));
        var departmentId = await AddDepartmentWithEmployeesAsync(count: 1);

        Assert.Contains($"href=\"/Employees?departmentId={departmentId}\"", await client.GetStringAsync("/Departments"));
    }

    [DatabaseFact]
    public async Task Employee_SeesOwnProfileOnly()
    {
        var user = await AddUserAsync(Roles.Employee);
        var departmentId = await AddDepartmentWithEmployeesAsync(count: 1);
        var own = await AddEmployeeAsync(departmentId, "Huda", user);
        var other = await AddEmployeeAsync(departmentId, "Omar");
        var client = await SignedInAsync(user);

        var profile = await HtmlAsync(await client.GetAsync("/MyProfile"));
        Assert.Contains("<h1>Huda User</h1>", profile);
        Assert.Contains("href=\"/MyProfile\"", profile); // The menu link.

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Employees")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/Employees/Details/{own}")).StatusCode);

        var hidden = await client.GetAsync($"/Employees/Details/{other}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Contains(UserMessages.NotFound, await HtmlAsync(hidden));
    }

    [DatabaseFact]
    public async Task Administrator_CannotOpenEmployees_AndHasNoProfileLink()
    {
        var client = await SignedInAsync(await AddUserAsync(Roles.SystemAdministrator));

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Employees")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/Employees/Details/1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/MyProfile")).StatusCode);
        Assert.DoesNotContain("/MyProfile", await client.GetStringAsync("/"));
    }

    [Fact]
    public void DisplayText_WritesValuesForPeople()
    {
        Assert.Equal("Full time", EmploymentType.FullTime.ToText());
        Assert.Equal("Contract ended", TerminationReason.ContractEnded.ToText());
        Assert.Equal("2 September 2024", new DateOnly(2024, 9, 2).ToText());
        Assert.Equal("2 Sep 2024", new DateOnly(2024, 9, 2).ToShortText());
    }

    private async Task<HttpClient> SignedInAsync(ApplicationUser user)
    {
        var client = NewClient();
        await SignInAsync(client, user.Email!, Password);
        return client;
    }

    private async Task<int> AddDepartmentWithEmployeesAsync(int count)
    {
        await using var db = database.CreateContext();
        var department = Department.Create(UniqueCode(), "Pages department");
        db.Departments.Add(department);
        await db.SaveChangesAsync();

        for (var i = 0; i < count; i++)
        {
            await AddEmployeeAsync(department.Id, "Test");
        }

        return department.Id;
    }

    private async Task<int> AddEmployeeAsync(int departmentId, string firstName, ApplicationUser? user = null)
    {
        await using var db = database.CreateContext();
        var position = Position.Create(UniqueCode(), "Pages position");
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var number = UniqueCode();
        var employee = Employee.Create(number, firstName, "User", $"{number}@test.local", new DateOnly(2025, 1, 1),
            EmploymentStatus.Active, EmploymentType.FullTime, departmentId, position.Id);
        if (user is not null)
        {
            employee.LinkUserAccount(user.Id);
        }

        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee.Id;
    }

    private static string UniqueCode() => $"G{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
