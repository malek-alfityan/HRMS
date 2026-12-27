using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.IntegrationTests.Database;

using Microsoft.AspNetCore.Mvc;

namespace HRMS.IntegrationTests.Web;

/// <summary>Reading employees through the API: the same people and values as on the site.</summary>
[Collection(DatabaseCollection.Name)]
public class EmployeesApiTests(TestDatabase database) : WebTest
{
    private const string Url = "/api/v1/employees";

    [DatabaseTheory]
    [InlineData(Roles.HRManager)]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.Auditor)]
    public async Task HrAndAuditor_SeeEveryone(string role)
    {
        var home = await database.AddHomeAsync();
        var id = await database.AddEmployeeAsync(home);
        var client = await SignedInAsync(role);

        Assert.Equal([id], await ListIdsAsync(client, $"departmentId={home.DepartmentId}"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Url}/{id}")).StatusCode);
    }

    [DatabaseFact]
    public async Task DepartmentManager_SeesOnlyThemselvesAndTheirReports()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var manager = await database.AddEmployeeAsync(home, userId: user.Id);
        var report = await database.AddEmployeeAsync(home, managerId: manager);
        var other = await database.AddEmployeeAsync(home);

        Assert.Equal([manager, report], (await ListIdsAsync(client, $"departmentId={home.DepartmentId}")).Order());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Url}/{report}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/{other}")).StatusCode);
    }

    [DatabaseFact]
    public async Task Employee_HasNoList_AndSeesOnlyTheirOwnRecord()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.Employee);
        var home = await database.AddHomeAsync();
        var own = await database.AddEmployeeAsync(home, userId: user.Id);
        var other = await database.AddEmployeeAsync(home);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Url}/{own}")).StatusCode);

        // The same answer for a hidden record and for one that does not exist.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/{other}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/0")).StatusCode);
    }

    [DatabaseFact]
    public async Task Administrator_SeesNothing()
    {
        var client = await SignedInAsync(Roles.SystemAdministrator);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Url}/1")).StatusCode);
    }

    [DatabaseFact]
    public async Task List_FiltersSortsAndPages()
    {
        var home = await database.AddHomeAsync("Api department");
        var amal = await database.AddEmployeeAsync(home, firstName: "Amal");
        var basel = await database.AddEmployeeAsync(home, firstName: "Basel", status: EmploymentStatus.Probation);
        var dina = await database.AddEmployeeAsync(home, firstName: "Dina");
        await database.EndServiceAsync(dina);
        var client = await SignedInAsync(Roles.HRManager);
        var department = $"departmentId={home.DepartmentId}";

        Assert.Equal([basel, amal], await ListIdsAsync(client, $"{department}&sort=Name&descending=true")); // Without who left.
        Assert.Equal([amal, basel, dina], await ListIdsAsync(client, $"{department}&sort=Name&status=All"));
        Assert.Equal([basel], await ListIdsAsync(client, $"{department}&status=Probation"));
        Assert.Equal([amal], await ListIdsAsync(client, $"{department}&search=ama"));

        var page = await client.GetFromJsonAsync<JsonElement>($"{Url}?{department}&sort=Name&page=2&pageSize=1");
        Assert.Equal((2, 1, 2, 2), (Number("page"), Number("pageSize"), Number("totalCount"), Number("pageCount")));
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("Basel User", row.GetProperty("name").GetString());
        Assert.Equal("Api department", row.GetProperty("department").GetString());
        Assert.Equal("Probation", row.GetProperty("status").GetString()); // The name, not a number.
        Assert.Equal("2025-01-01", row.GetProperty("hireDate").GetString());

        int Number(string name) => page.GetProperty(name).GetInt32();
    }

    [DatabaseTheory]
    [InlineData("pageSize=101", "PageSize")]
    [InlineData("pageSize=0", "PageSize")]
    [InlineData("page=0", "Page")]
    [InlineData("status=Nobody", "Status")]
    [InlineData("sort=Password", "Sort")]
    public async Task List_RefusesValuesItDoesNotKnow(string query, string field)
    {
        var client = await SignedInAsync(Roles.HRManager);

        var response = await client.GetAsync($"{Url}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [DatabaseFact]
    public async Task Reasons_AreOnlyForHrAndTheAuditor()
    {
        var (managerClient, user) = await AddSignedInUserAsync(Roles.DepartmentManager);
        var home = await database.AddHomeAsync();
        var manager = await database.AddEmployeeAsync(home, userId: user.Id);
        var suspended = await database.AddEmployeeAsync(home, managerId: manager, status: EmploymentStatus.Suspended);
        var left = await database.AddEmployeeAsync(home, managerId: manager);
        await database.EndServiceAsync(left);

        foreach (var client in new[] { await SignedInAsync(Roles.HROfficer), await SignedInAsync(Roles.Auditor) })
        {
            Assert.Equal("Test", await ValueAsync(client, suspended, "suspensionReason"));
            Assert.Equal("Resignation", await ValueAsync(client, left, "terminationReason"));
            Assert.Equal("Test", await ValueAsync(client, left, "terminationNote"));
        }

        Assert.Equal("Suspended", await ValueAsync(managerClient, suspended, "status"));
        Assert.Null(await ValueAsync(managerClient, suspended, "suspensionReason"));
        Assert.Null(await ValueAsync(managerClient, left, "terminationReason"));
        Assert.Null(await ValueAsync(managerClient, left, "terminationNote"));
    }

    private static async Task<string?> ValueAsync(HttpClient client, int id, string name) =>
        (await client.GetFromJsonAsync<JsonElement>($"{Url}/{id}")).GetProperty(name).GetString();

    private static async Task<int[]> ListIdsAsync(HttpClient client, string query) =>
        [.. (await client.GetFromJsonAsync<JsonElement>($"{Url}?{query}")).GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32())];
}
