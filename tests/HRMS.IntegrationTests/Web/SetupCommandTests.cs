using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;
using HRMS.IntegrationTests.Database;
using HRMS.Web.Services;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>"HRMS.Web --setup" on a database of its own, because it needs an empty one.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class SetupCommandTests : IAsyncLifetime
{
    private const string Password = "Correct_Pass1!";

    private static readonly string[] _people = ["admin@test.local", "Rana", "Haddad", "rana@test.local", "2024-03-31"];
    private static readonly string[] _passwords = [Password, Password, Password, Password];

    private readonly WebApp _app = new();

    [DatabaseFact]
    public async Task EmptyDatabase_GetsWhatTheSystemNeedsToStart()
    {
        var (exitCode, text) = await RunAsync(_people, _passwords);

        Assert.True(exitCode == 0, text);
        Assert.DoesNotContain(Password, text);
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HrmsDbContext>();
        Assert.Equal(Roles.All.Count, await db.Roles.CountAsync());
        Assert.Equal(4, await db.LeaveTypes.CountAsync());
        Assert.Equal(1, await db.WorkSettings.CountAsync());

        var accounts = await (
            from user in db.Users
            join userRole in db.UserRoles on user.Id equals userRole.UserId
            join role in db.Roles on userRole.RoleId equals role.Id
            orderby user.Email
            select new { user.Id, user.Email, Role = role.Name, user.MustChangePassword }).ToListAsync();
        Assert.Equal(
            [("admin@test.local", Roles.SystemAdministrator, true), ("rana@test.local", Roles.HRManager, true)],
            accounts.Select(a => (a.Email!, a.Role!, a.MustChangePassword)));

        var employee = await db.Employees.SingleAsync();
        Assert.Equal(
            (accounts[1].Id, "EMP-0001", new DateOnly(2024, 3, 31), EmploymentStatus.Active),
            (employee.IdentityUserId, employee.EmployeeNumber, employee.HireDate, employee.EmploymentStatus));
        Assert.Equal(employee.Id, (await db.Departments.SingleAsync()).ManagerEmployeeId);
        Assert.Equal(2, await db.AuditLogs.CountAsync(log => log.Action == "User.Created"));

        // The second time it changes nothing and asks nothing.
        var (again, message) = await RunAsync([], []);
        Assert.Equal(1, again);
        Assert.Contains("already has accounts", message);
        Assert.Equal(2, await db.Users.CountAsync());
    }

    [DatabaseFact]
    public async Task WrongAnswers_AreAskedAgain()
    {
        var (exitCode, text) = await RunAsync(
            ["", "not an email", "admin@test.local", "Rana", "Haddad", "ADMIN@test.local", "rana@test.local", "31/3/2024", "2024-03-31"],
            ["short", Password, "Another_Pass1!", .. _passwords]);

        Assert.True(exitCode == 0, text);
        Assert.Contains("Please enter a value.", text);
        Assert.Contains(UserMessages.AccountEmailNotValid, text);
        Assert.Contains("different from the Admin's", text);
        Assert.Contains("such as 2024-03-31", text);
        Assert.Contains("Use at least 8 characters", text);
        Assert.Contains("The two passwords are not the same.", text);
    }

    [DatabaseFact]
    public async Task StoppedOrRefused_SavesNothing()
    {
        var (stopped, stoppedText) = await RunAsync(_people[..2], _passwords);
        Assert.Equal(1, stopped);
        Assert.Contains("Nothing was saved.", stoppedText);

        // The hire date is refused only when the employee is saved, after the Admin's account.
        var (refused, refusedText) = await RunAsync([.. _people[..4], "0225-03-31"], _passwords);
        Assert.Equal(1, refused);
        Assert.Contains(UserMessages.HireDateNotValid, refusedText);

        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HrmsDbContext>();
        Assert.False(await db.Users.AnyAsync() || await db.Roles.AnyAsync() || await db.LeaveTypes.AnyAsync() || await db.Departments.AnyAsync());
    }

    [DatabaseFact]
    public async Task DatabaseWithoutTables_IsRefused()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<HrmsDbContext>().Database.EnsureDeletedAsync();

        var (exitCode, text) = await RunAsync(_people, _passwords);

        Assert.Equal(1, exitCode);
        Assert.Contains("Apply the migrations first", text);
    }

    public async Task InitializeAsync()
    {
        if (TestDatabase.IsAvailable)
        {
            await using var scope = _app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HrmsDbContext>();
            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (TestDatabase.IsAvailable)
        {
            await using var scope = _app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<HrmsDbContext>().Database.EnsureDeletedAsync();
        }

        await _app.DisposeAsync();
    }

    private async Task<(int ExitCode, string Text)> RunAsync(string[] answers, string[] passwords)
    {
        var output = new StringWriter();
        var hidden = new Queue<string>(passwords);
        var command = new SetupCommand(
            _app.Services,
            new StringReader(string.Join('\n', answers)),
            output,
            () => hidden.TryDequeue(out var password) ? password : null);
        return (await command.RunAsync(), output.ToString());
    }

    private sealed class WebApp : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            var database = new SqlConnectionStringBuilder(TestDatabase.ConnectionString);
            database.InitialCatalog += "Setup";
            builder.UseEnvironment("Testing"); // Not Development, so no sample data is written.
            builder.UseSetting("ConnectionStrings:Hrms", database.ConnectionString);
            builder.UseSetting("Hrms:MissingCheckOutScanMinutes", "0");
            builder.UseSetting("Hrms:SuspensionEndScanMinutes", "0");
            builder.UseSetting("Hrms:ContractEndScanMinutes", "0");
        }
    }
}
