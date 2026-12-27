using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.IntegrationTests.Database;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Web;

/// <summary>Adding, changing and deleting employees through the API: the same rules as the forms.</summary>
[Collection(DatabaseCollection.Name)]
public class EmployeeChangesApiTests(TestDatabase database) : WebTest
{
    private const string Url = "/api/v1/employees";

    [DatabaseTheory]
    [InlineData(Roles.HRManager)]
    [InlineData(Roles.HROfficer)]
    public async Task Hr_AddsAnEmployee_ThenChangesTheDetails(string role)
    {
        var home = await database.AddHomeAsync();
        var manager = await database.AddEmployeeAsync(home);
        var client = await SignedInAsync(role);
        var details = NewEmployee(home);
        details["managerEmployeeId"] = manager;
        details["phone"] = "0791111111";

        var added = await SendAsync(client, HttpMethod.Post, Url, details);

        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var employee = await JsonAsync(added);
        var url = $"{Url}/{employee.GetProperty("id").GetInt32()}";
        Assert.Equal(url, added.Headers.Location!.AbsolutePath);
        Assert.StartsWith("EMP-", employee.GetProperty("employeeNumber").GetString());
        Assert.Equal("Probation", employee.GetProperty("status").GetString()); // As in the form, when nothing is chosen.
        Assert.Equal("Sami User", employee.GetProperty("manager").GetString());

        details["firstName"] = "Samir";
        details["phone"] = null;
        details["version"] = VersionOf(employee);
        var changed = await SendAsync(client, HttpMethod.Put, url, details);

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var after = await JsonAsync(changed);
        Assert.Equal("Samir", after.GetProperty("firstName").GetString());
        Assert.Null(after.GetProperty("phone").GetString());
        Assert.NotEqual(VersionOf(employee), VersionOf(after));
        Assert.Equal(after.GetRawText(), (await client.GetFromJsonAsync<JsonElement>(url)).GetRawText());
    }

    [DatabaseFact]
    public async Task OldVersion_IsAConflict_AndKeepsTheOtherChange()
    {
        var home = await database.AddHomeAsync();
        var id = await database.AddEmployeeAsync(home);
        var client = await SignedInAsync(Roles.HRManager);
        var details = NewEmployee(home);
        details["version"] = await VersionAsync(client, id);
        details["phone"] = "0792222222";
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, $"{Url}/{id}", details)).StatusCode);

        details["phone"] = "0791111111"; // Still with the first version.
        await AssertProblemAsync(
            await SendAsync(client, HttpMethod.Put, $"{Url}/{id}", details),
            HttpStatusCode.Conflict, UserMessages.RecordChangedByAnotherUser);
        await AssertProblemAsync(
            await SendAsync(client, HttpMethod.Delete, DeleteUrl(id, (string)details["version"]!)),
            HttpStatusCode.Conflict, UserMessages.RecordChangedByAnotherUser);

        Assert.Equal("0792222222", (await LoadAsync(id)).Phone);
    }

    [DatabaseFact]
    public async Task HrManager_DeletesARecordAddedByMistake()
    {
        var id = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var client = await SignedInAsync(Roles.HRManager);

        var deleted = await SendAsync(client, HttpMethod.Delete, DeleteUrl(id, await VersionAsync(client, id)));

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/{id}")).StatusCode);
        Assert.True((await LoadAsync(id)).IsDeleted); // Still in the database, so it can be restored.
    }

    [DatabaseFact]
    public async Task OldRecord_CannotBeDeleted()
    {
        var id = await database.AddEmployeeAsync(await database.AddHomeAsync());
        await using (var db = database.CreateContext())
        {
            await db.Employees.Where(e => e.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.CreatedAtUtc, DateTime.UtcNow.AddHours(-25)));
        }

        var client = await SignedInAsync(Roles.HRManager);

        await AssertProblemAsync(
            await SendAsync(client, HttpMethod.Delete, DeleteUrl(id, await VersionAsync(client, id))),
            HttpStatusCode.BadRequest, UserMessages.DeleteTimePassed);
        Assert.False((await LoadAsync(id)).IsDeleted);
    }

    [DatabaseFact]
    public async Task Problems_NameTheirField()
    {
        var home = await database.AddHomeAsync();
        await database.AddEmployeeAsync(home, email: "taken.api@test.local");
        var id = await database.AddEmployeeAsync(home);
        var client = await SignedInAsync(Roles.HRManager);

        Assert.Equal(
            ["DepartmentId", "EmploymentType", "FirstName", "HireDate", "LastName", "PositionId", "WorkEmail"],
            (await ErrorsAsync(HttpMethod.Post, Url, [])).Keys.Order());

        var details = NewEmployee(home);
        details["workEmail"] = "taken.api@test.local";
        Assert.Equal([UserMessages.WorkEmailInUse], (await ErrorsAsync(HttpMethod.Post, Url, details))["WorkEmail"]);
        Assert.Equal([UserMessages.VersionRequired], (await ErrorsAsync(HttpMethod.Put, $"{Url}/{id}", details))["Version"]);
        Assert.Equal([UserMessages.VersionRequired], (await ErrorsAsync(HttpMethod.Delete, $"{Url}/{id}"))["version"]);

        async Task<IDictionary<string, string[]>> ErrorsAsync(
            HttpMethod method, string url, Dictionary<string, object?>? body = null)
        {
            var response = await SendAsync(client, method, url, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors;
        }
    }

    [DatabaseTheory]
    [InlineData("Boss")]
    [InlineData(99)]
    public async Task UnknownValue_IsRefusedWithoutTechnicalDetails(object employmentType)
    {
        var client = await SignedInAsync(Roles.HRManager);
        var details = NewEmployee(await database.AddHomeAsync());
        details["employmentType"] = employmentType;

        var response = await SendAsync(client, HttpMethod.Post, Url, details);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("employmentType", text);
        Assert.DoesNotContain("HRMS.", text);
    }

    [DatabaseFact]
    public async Task ClosedOrMissingRecord_IsNotFound()
    {
        var home = await database.AddHomeAsync();
        var left = await database.AddEmployeeAsync(home);
        await database.EndServiceAsync(left);
        var client = await SignedInAsync(Roles.HRManager);
        var details = NewEmployee(home);
        details["version"] = await VersionAsync(client, left);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Put, $"{Url}/{left}", details)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Put, $"{Url}/0", details)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await SendAsync(client, HttpMethod.Delete, DeleteUrl(0, (string)details["version"]!))).StatusCode);
    }

    [DatabaseTheory]
    [InlineData(Roles.HROfficer, true)]
    [InlineData(Roles.Auditor, false)]
    [InlineData(Roles.DepartmentManager, false)]
    [InlineData(Roles.Employee, false)]
    [InlineData(Roles.SystemAdministrator, false)]
    public async Task OtherRoles_CannotDelete_AndOnlyTheOfficerEdits(string role, bool canEdit)
    {
        var home = await database.AddHomeAsync();
        var (client, user) = await AddSignedInUserAsync(role);
        var id = await database.AddEmployeeAsync(home, userId: user.Id); // Their own record, so every role finds it.
        var version = await VersionAsync(await SignedInAsync(Roles.HRManager), id);

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Delete, DeleteUrl(id, version))).StatusCode);
        if (canEdit)
        {
            return;
        }

        var details = NewEmployee(home);
        details["version"] = version;
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, Url, details)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, $"{Url}/{id}", details)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Url}/options")).StatusCode);
        if (role != Roles.SystemAdministrator) // Who sees no employees at all.
        {
            Assert.Null(await VersionAsync(client, id));
        }
    }

    [DatabaseFact]
    public async Task WithoutTheToken_NothingChanges()
    {
        var home = await database.AddHomeAsync();
        var id = await database.AddEmployeeAsync(home);
        var client = await SignedInAsync(Roles.HRManager);
        var version = await VersionAsync(client, id);
        var details = NewEmployee(home);
        details["version"] = version;

        // Everything else is right, so only the token can be the reason.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Url, details)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"{Url}/{id}", details)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync(DeleteUrl(id, version))).StatusCode);

        Assert.Equal(version, await VersionAsync(client, id));
        await using var db = database.CreateContext();
        Assert.Equal(1, await db.Employees.CountAsync(e => e.DepartmentId == home.DepartmentId));
    }

    [DatabaseFact]
    public async Task Officer_GetsTheOptionsOfTheAddForm()
    {
        var home = await database.AddHomeAsync("Options department");
        var closed = await database.AddHomeAsync();
        var employee = await database.AddEmployeeAsync(home);
        await using (var db = database.CreateContext())
        {
            await db.Departments.Where(d => d.Id == closed.DepartmentId)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.IsActive, false));
        }

        var client = await SignedInAsync(Roles.HROfficer);

        var start = await client.GetFromJsonAsync<JsonElement>($"{Url}/options");
        Assert.Contains(home.DepartmentId, Ids(start, "departments"));
        Assert.DoesNotContain(closed.DepartmentId, Ids(start, "departments"));
        Assert.Empty(Ids(start, "positions"));
        Assert.Empty(Ids(start, "managers"));

        var chosen = await client.GetFromJsonAsync<JsonElement>($"{Url}/options?departmentId={home.DepartmentId}");
        Assert.Contains(home.PositionId, Ids(chosen, "positions"));
        Assert.Equal([employee], Ids(chosen, "managers"));

        static int[] Ids(JsonElement options, string name) =>
            [.. options.GetProperty(name).EnumerateArray().Select(option => option.GetProperty("id").GetInt32())];
    }

    private static Dictionary<string, object?> NewEmployee(TestHome home) => new()
    {
        ["firstName"] = "Sami",
        ["lastName"] = "Nasser",
        ["workEmail"] = $"{Guid.NewGuid():N}@test.local",
        ["employmentType"] = "FullTime",
        ["hireDate"] = "2025-01-01",
        ["departmentId"] = home.DepartmentId,
        ["positionId"] = home.PositionId,
    };

    /// <summary>Takes the anti-forgery token first, like a program that uses the API.</summary>
    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, Dictionary<string, object?>? body = null)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/v1/antiforgery-token")).GetProperty("token").GetString();
        var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("RequestVerificationToken", token);
        return await client.SendAsync(request);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected, string message)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(message, (await JsonAsync(response)).GetProperty("detail").GetString());
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static string DeleteUrl(int id, string version) => $"{Url}/{id}?version={Uri.EscapeDataString(version)}";

    private static string VersionOf(JsonElement employee) => employee.GetProperty("version").GetString()!;

    private static async Task<string> VersionAsync(HttpClient client, int id) =>
        VersionOf(await client.GetFromJsonAsync<JsonElement>($"{Url}/{id}"));

    private async Task<Employee> LoadAsync(int id)
    {
        await using var db = database.CreateContext();
        return await db.Employees.IgnoreQueryFilters().SingleAsync(e => e.Id == id);
    }
}
