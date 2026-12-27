using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.LeaveManagement;
using HRMS.IntegrationTests.Database;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>Leave requests through the API. The rules are tested in MyLeaveRequestsTests, and who decides in LeaveApprovalTests.</summary>
[Collection(DatabaseCollection.Name)]
public class LeaveRequestsApiTests(TestDatabase database) : WebTest
{
    private const string Url = "/api/v1/leave-requests";

    /// <summary>A Sunday in the next days.</summary>
    private DateOnly Sunday
    {
        get
        {
            var today = Services.GetRequiredService<CompanyClock>().Today;
            return today.AddDays(7 - (int)today.DayOfWeek);
        }
    }

    [DatabaseFact]
    public async Task Employee_ChoosesATypeAndSubmits()
    {
        var (client, employee) = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee, balance: 5);

        var option = (await client.GetFromJsonAsync<JsonElement>($"{Url}/options")).EnumerateArray()
            .Single(o => o.GetProperty("id").GetInt32() == type);
        Assert.Equal(5m, Balance(option).GetProperty("availableDays").GetDecimal());

        var details = NewRequest(type, Sunday, Sunday.AddDays(1));
        details["reason"] = "Family visit";
        var submitted = await SendAsync(client, HttpMethod.Post, Url, details);

        Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        var request = await submitted.Content.ReadFromJsonAsync<JsonElement>();
        var url = $"{Url}/{request.GetProperty("id").GetInt32()}";
        Assert.Equal(url, submitted.Headers.Location!.AbsolutePath);
        Assert.Equal(2, request.GetProperty("workingDays").GetInt32());
        Assert.Equal("PendingHr", request.GetProperty("status").GetString()); // No manager, so HR decides.
        Assert.Equal("Family visit", request.GetProperty("reason").GetString());
        Assert.Equal(request.GetRawText(), (await client.GetFromJsonAsync<JsonElement>(url)).GetRawText());

        option = (await client.GetFromJsonAsync<JsonElement>($"{Url}/options")).EnumerateArray()
            .Single(o => o.GetProperty("id").GetInt32() == type);
        Assert.Equal(3m, Balance(option).GetProperty("availableDays").GetDecimal());

        JsonElement Balance(JsonElement choice) =>
            choice.GetProperty("balances").EnumerateArray().Single(b => b.GetProperty("year").GetInt32() == Sunday.Year);
    }

    [DatabaseFact]
    public async Task Mine_HasOnlyTheOwnRequests_InPages()
    {
        var home = await database.AddHomeAsync();
        var (client, employee) = await AddPersonAsync(Roles.Employee, home);
        var (other, _) = await AddPersonAsync(Roles.Employee, home);
        var type = await AddTypeAsync(employee);
        var first = await SubmitAsync(client, type, Sunday);
        var second = await SubmitAsync(client, type, Sunday.AddDays(1));
        await SubmitAsync(other, type, Sunday);

        var page = await client.GetFromJsonAsync<JsonElement>($"{Url}?page=2&pageSize=1");

        Assert.Equal((2, 2), (page.GetProperty("totalCount").GetInt32(), page.GetProperty("pageCount").GetInt32()));
        Assert.Equal([first], Ids(page)); // The latest first day is on page 1.
        Assert.Equal([second, first], Ids(await client.GetFromJsonAsync<JsonElement>(Url)));
    }

    [DatabaseFact]
    public async Task Waiting_HasOnlyWhatTheUserDecides()
    {
        var home = await database.AddHomeAsync();
        var (manager, managerId) = await AddPersonAsync(Roles.DepartmentManager, home);
        var (otherManager, _) = await AddPersonAsync(Roles.DepartmentManager, home);
        var (officer, _) = await AddPersonAsync(Roles.HROfficer, await database.AddHomeAsync());
        var (employee, employeeId) = await AddPersonAsync(Roles.Employee, home, managerId);
        var type = await AddTypeAsync(employeeId);
        var early = await SubmitAsync(employee, type, Sunday);
        var late = await SubmitAsync(employee, type, Sunday.AddDays(1));

        var waiting = await manager.GetFromJsonAsync<JsonElement>($"{Url}?view=Waiting");

        Assert.Equal([early, late], Ids(waiting));
        var row = waiting.GetProperty("items")[0];
        Assert.Equal("Sami User", row.GetProperty("employee").GetString());
        Assert.Equal("PendingManager", row.GetProperty("status").GetString());
        Assert.Equal([late], Ids(await manager.GetFromJsonAsync<JsonElement>($"{Url}?view=Waiting&page=9&pageSize=1")));
        Assert.Empty(Ids(await manager.GetFromJsonAsync<JsonElement>(Url))); // Not the manager's own.
        Assert.Empty(Ids(await otherManager.GetFromJsonAsync<JsonElement>($"{Url}?view=Waiting")));
        Assert.DoesNotContain(early, Ids(await officer.GetFromJsonAsync<JsonElement>($"{Url}?view=Waiting&pageSize=100")));
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync($"{Url}?view=Waiting")).StatusCode);
    }

    [DatabaseFact]
    public async Task RequestOfSomeoneElse_IsNotFound_EvenForHr()
    {
        var home = await database.AddHomeAsync();
        var (owner, ownerId) = await AddPersonAsync(Roles.Employee, home);
        var id = await SubmitAsync(owner, await AddTypeAsync(ownerId), Sunday);

        foreach (var role in new[] { Roles.Employee, Roles.HRManager })
        {
            var (other, _) = await AddPersonAsync(role, home);

            // The same answer for a hidden request and for one that does not exist.
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{Url}/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{Url}/0")).StatusCode);
        }
    }

    [DatabaseFact]
    public async Task Problems_NameTheirField_AndNothingIsSaved()
    {
        var (client, employee) = await AddPersonAsync(Roles.Employee, await database.AddHomeAsync());
        var type = await AddTypeAsync(employee, balance: 1);

        Assert.Equal(["EndDate", "LeaveTypeId", "StartDate"], (await ErrorsAsync([])).Keys.Order());
        Assert.Equal(
            [UserMessages.LeaveEndBeforeStart], (await ErrorsAsync(NewRequest(type, Sunday, Sunday.AddDays(-1))))["EndDate"]);
        Assert.Equal(
            [UserMessages.LeaveBalanceNotEnough], (await ErrorsAsync(NewRequest(type, Sunday, Sunday.AddDays(1))))["EndDate"]);
        Assert.Equal([UserMessages.LeaveTypeNotAvailable], (await ErrorsAsync(NewRequest(0, Sunday, Sunday)))["LeaveTypeId"]);

        var withoutToken = await client.PostAsJsonAsync(Url, NewRequest(type, Sunday, Sunday));
        Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);

        await using var db = database.CreateContext();
        Assert.False(await db.LeaveRequests.AnyAsync(r => r.EmployeeId == employee));

        async Task<IDictionary<string, string[]>> ErrorsAsync(Dictionary<string, object?> body)
        {
            var response = await SendAsync(client, HttpMethod.Post, Url, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors;
        }
    }

    [DatabaseTheory]
    [InlineData(Roles.Auditor)]
    [InlineData(Roles.SystemAdministrator)]
    public async Task RolesWithoutLeave_AreRefused(string role)
    {
        var (client, employee) = await AddPersonAsync(role, await database.AddHomeAsync());
        var details = NewRequest(await AddTypeAsync(employee), Sunday, Sunday);

        foreach (var url in new[] { Url, $"{Url}?view=Waiting", $"{Url}/options", $"{Url}/1" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, Url, details)).StatusCode);
    }

    [DatabaseFact]
    public async Task AccountWithoutAnEmployeeRecord_CannotSubmit()
    {
        var client = await SignedInAsync(Roles.HRManager);

        var response = await SendAsync(client, HttpMethod.Post, Url, NewRequest(1, Sunday, Sunday));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(Ids(await client.GetFromJsonAsync<JsonElement>(Url)));
    }

    private async Task<(HttpClient Client, int EmployeeId)> AddPersonAsync(string role, TestHome home, int? managerId = null)
    {
        var (client, user) = await AddSignedInUserAsync(role);
        return (client, await database.AddEmployeeAsync(home, managerId, user.Id));
    }

    /// <param name="balance">Null for a type without a balance.</param>
    private async Task<int> AddTypeAsync(int employeeId, decimal? balance = null)
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create(
            $"Type {TestData.UniqueCode()}", null, true, balance is not null, balance is null ? 0 : 14, false);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        if (balance is not null)
        {
            db.LeaveBalances.Add(LeaveBalance.Create(employeeId, type.Id, Sunday.Year, balance.Value));
            await db.SaveChangesAsync();
        }

        return type.Id;
    }

    private static async Task<int> SubmitAsync(HttpClient client, int typeId, DateOnly day)
    {
        var response = await SendAsync(client, HttpMethod.Post, Url, NewRequest(typeId, day, day));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static Dictionary<string, object?> NewRequest(int typeId, DateOnly start, DateOnly end) => new()
    {
        ["leaveTypeId"] = typeId,
        ["startDate"] = $"{start:yyyy-MM-dd}",
        ["endDate"] = $"{end:yyyy-MM-dd}",
    };

    private static int[] Ids(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt32())];
}
