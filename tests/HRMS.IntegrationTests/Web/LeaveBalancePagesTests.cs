using System.Net;
using System.Text.RegularExpressions;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.IntegrationTests.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>
/// Leave balances (UC-22). Generating covers every employee in the shared test database,
/// so each test looks only at its own employee and leave type.
/// </summary>
[Collection(DatabaseCollection.Name)]
public partial class LeaveBalancePagesTests(TestDatabase database) : WebTest
{
    private const string GenerateUrl = "/LeaveBalances/Generate";

    private int ThisYear => Services.GetRequiredService<CompanyClock>().Today.Year;

    [DatabaseFact]
    public async Task Generate_ShowsASummaryFirst_ThenSavesOnce()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var typeId = await AddTypeAsync();
        var employeeId = await database.AddEmployeeAsync(await database.AddHomeAsync());

        var summary = await client.GetStringAsync(GenerateUrl);
        Assert.Contains(await NumberOfAsync(employeeId), summary);
        Assert.Null(await FindAsync(employeeId, typeId));

        var saved = await ConfirmAsync(client);
        Assert.Equal("/LeaveBalances", saved.Headers.Location?.OriginalString);
        Assert.Contains(UserMessages.LeaveBalancesGenerated, await HtmlAsync(await client.GetAsync("/LeaveBalances")));
        var balance = await FindAsync(employeeId, typeId);
        Assert.Equal((14m, 0m, false), (balance!.EntitledDays, balance.CarriedOverDays, balance.IsLimitedByProbation));

        // Everything is complete now, so there is nothing left to confirm.
        Assert.Contains("up to date", await client.GetStringAsync(GenerateUrl));

        // An employee added later is the only one in the next summary.
        var laterId = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var next = await client.GetStringAsync(GenerateUrl);
        Assert.Contains(await NumberOfAsync(laterId), next);
        Assert.DoesNotContain(await NumberOfAsync(employeeId), next);
    }

    [DatabaseFact]
    public async Task UnusedDays_MoveForOneYearOnly()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var carries = await AddTypeAsync();
        var expires = await AddTypeAsync(carriesOver: false);
        var employeeId = await database.AddEmployeeAsync(await database.AddHomeAsync());
        await using (var db = database.CreateContext())
        {
            foreach (var typeId in new[] { carries, expires })
            {
                // 5 days came from the year before; 3 of them were not used and expire.
                var lastYear = LeaveBalance.Create(employeeId, typeId, ThisYear - 1, 14, carriedOverDays: 5);
                lastYear.Deduct(2);
                db.LeaveBalances.Add(lastYear);
            }

            await db.SaveChangesAsync();
        }

        await ConfirmAsync(client);

        Assert.Equal(14, (await FindAsync(employeeId, carries))!.CarriedOverDays);
        Assert.Equal(0, (await FindAsync(employeeId, expires))!.CarriedOverDays);
    }

    [DatabaseFact]
    public async Task Probation_GetsThreeMonths_AndTheRestAfterItEnds()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var typeId = await AddTypeAsync();
        var employeeId = await database.AddEmployeeAsync(await database.AddHomeAsync(), status: EmploymentStatus.Probation);

        await ConfirmAsync(client);
        var balance = await FindAsync(employeeId, typeId);
        Assert.Equal((3.5m, true), (balance!.EntitledDays, balance.IsLimitedByProbation));

        await using (var db = database.CreateContext())
        {
            (await db.LeaveBalances.SingleAsync(b => b.Id == balance.Id)).Deduct(1);
            (await db.Employees.SingleAsync(e => e.Id == employeeId)).Activate(TestData.Today);
            await db.SaveChangesAsync();
        }

        Assert.Contains("Was 3.5 during probation", await client.GetStringAsync(GenerateUrl));
        await ConfirmAsync(client);

        balance = await FindAsync(employeeId, typeId);
        Assert.Equal((14m, 13m, false), (balance!.EntitledDays, balance.RemainingDays, balance.IsLimitedByProbation));
    }

    [DatabaseFact]
    public async Task SuspendedAndFormerEmployees_AndInactiveTypes_AreLeftOut()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var active = await AddTypeAsync();
        var inactive = await AddTypeAsync(isActive: false);
        var home = await database.AddHomeAsync();
        var working = await database.AddEmployeeAsync(home);
        var suspended = await database.AddEmployeeAsync(home, status: EmploymentStatus.Suspended);
        var former = await database.AddEmployeeAsync(home);
        await using (var db = database.CreateContext())
        {
            (await db.Employees.Include(e => e.History).SingleAsync(e => e.Id == former))
                .Terminate(TestData.HireDate.AddDays(30), TerminationReason.Resignation, "Test");
            await db.SaveChangesAsync();
        }

        await ConfirmAsync(client);

        Assert.NotNull(await FindAsync(working, active));
        Assert.Null(await FindAsync(working, inactive));
        Assert.Null(await FindAsync(suspended, active));
        Assert.Null(await FindAsync(former, active));
    }

    [DatabaseFact]
    public async Task ChangedSummary_IsNotSaved_UntilItIsConfirmedAgain()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var typeId = await AddTypeAsync();
        var home = await database.AddHomeAsync();
        var first = await database.AddEmployeeAsync(home);
        var oldChecksum = ChecksumIn(await client.GetStringAsync(GenerateUrl));
        var second = await database.AddEmployeeAsync(home);

        var html = await HtmlAsync(await PostFormAsync(client, GenerateUrl, GenerateUrl, new() { ["checksum"] = oldChecksum }));

        Assert.Contains(UserMessages.LeaveBalancesChanged, html);
        Assert.Contains(await NumberOfAsync(second), html);
        Assert.NotEqual(oldChecksum, ChecksumIn(html));
        Assert.Null(await FindAsync(first, typeId));
    }

    [DatabaseFact]
    public async Task TwoConfirmationsAtTheSameMoment_SaveOnce()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var typeId = await AddTypeAsync();
        var employeeId = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var checksum = ChecksumIn(await client.GetStringAsync(GenerateUrl));

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            PostFormAsync(client, "/LeaveTypes/Create", GenerateUrl, new() { ["checksum"] = checksum })));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Redirect], responses.Select(r => r.StatusCode).Order());
        Assert.NotNull(await FindAsync(employeeId, typeId));
    }

    [DatabaseFact]
    public async Task List_ShowsOneTypeAndYear_AndCanBeSearched()
    {
        var client = await SignedInAsync(Roles.HRManager);
        var typeId = await AddTypeAsync();
        var home = await database.AddHomeAsync();
        var employeeId = await database.AddEmployeeAsync(home);
        await using (var db = database.CreateContext())
        {
            var balance = LeaveBalance.Create(employeeId, typeId, ThisYear, 14, 3.5m);
            balance.Deduct(2);
            db.LeaveBalances.Add(balance);
            await db.SaveChangesAsync();
        }

        var number = await NumberOfAsync(employeeId);
        var url = $"/LeaveBalances?leaveTypeId={typeId}&departmentId={home.DepartmentId}&search={number}";

        var html = await client.GetStringAsync(url);
        Assert.Contains($"<td>{number}</td>", html);
        Assert.Contains("<strong>15.5</strong>", html);
        Assert.DoesNotContain($"<td>{number}</td>", await client.GetStringAsync($"{url}&year={ThisYear - 1}"));
    }

    [DatabaseFact]
    public async Task Employee_SeesOnlyTheirOwnBalancesOnMyProfile()
    {
        var (client, user) = await AddSignedInUserAsync(Roles.Employee);
        var home = await database.AddHomeAsync();
        var own = await database.AddEmployeeAsync(home, userId: user.Id);
        var other = await database.AddEmployeeAsync(home);
        Assert.Contains("not available yet", await client.GetStringAsync("/MyProfile"));

        var typeId = await AddTypeAsync();
        await using (var db = database.CreateContext())
        {
            db.LeaveBalances.AddRange(
                LeaveBalance.Create(own, typeId, ThisYear, 14, 4),
                LeaveBalance.Create(own, typeId, ThisYear - 1, 9),
                LeaveBalance.Create(other, typeId, ThisYear, 11));
            await db.SaveChangesAsync();
        }

        var html = await client.GetStringAsync("/MyProfile");
        Assert.Contains("<strong>18</strong> of 18 days left", html);
        Assert.Contains($"Includes 4 carried over from {ThisYear - 1}", html);
        Assert.Single(DaysLeftPattern().Matches(html));
    }

    [DatabaseTheory]
    [InlineData(Roles.HROfficer)]
    [InlineData(Roles.SystemAdministrator)]
    [InlineData(Roles.Employee)]
    public async Task OtherRoles_CannotOpenOrGenerate(string role)
    {
        var client = await SignedInAsync(role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/LeaveBalances")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(GenerateUrl)).StatusCode);
        var post = await PostFormAsync(client, "/", GenerateUrl, new() { ["checksum"] = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
    }

    private static async Task<HttpResponseMessage> ConfirmAsync(HttpClient client)
    {
        var checksum = ChecksumIn(await client.GetStringAsync(GenerateUrl));
        var response = await PostFormAsync(client, GenerateUrl, GenerateUrl, new() { ["checksum"] = checksum });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response;
    }

    private async Task<int> AddTypeAsync(bool carriesOver = true, bool isActive = true)
    {
        await using var db = database.CreateContext();
        var type = LeaveType.Create(
            $"Type {TestData.UniqueCode()}", null, true, true, 14, false, isProrated: true, carriesOver: carriesOver);
        if (!isActive)
        {
            type.Deactivate();
        }

        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        return type.Id;
    }

    private async Task<LeaveBalance?> FindAsync(int employeeId, int typeId)
    {
        var year = ThisYear;
        await using var db = database.CreateContext();
        return await db.LeaveBalances.SingleOrDefaultAsync(
            b => b.EmployeeId == employeeId && b.LeaveTypeId == typeId && b.Year == year);
    }

    private async Task<string> NumberOfAsync(int employeeId)
    {
        await using var db = database.CreateContext();
        return await db.Employees.Where(e => e.Id == employeeId).Select(e => e.EmployeeNumber).SingleAsync();
    }

    private static string ChecksumIn(string html) => ChecksumPattern().Match(html).Groups[1].Value;

    [GeneratedRegex("name=\"checksum\" value=\"([0-9A-F]+)\"")]
    private static partial Regex ChecksumPattern();

    [GeneratedRegex("days left")]
    private static partial Regex DaysLeftPattern();
}
