using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Notifications.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Employees;
using HRMS.IntegrationTests.Database;
using HRMS.Web.Models;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.IntegrationTests.Web;

/// <summary>The search for contracts that end soon, and who is notified.</summary>
[Collection(DatabaseCollection.Name)]
public class ContractEndTests(TestDatabase database) : WebTest
{
    private DateOnly Today => Services.GetRequiredService<CompanyClock>().Today;

    [DatabaseFact]
    public async Task ContractThatEndsSoon_NotifiesHr_Once_AndOpensTheProfile()
    {
        var (officerClient, officer) = await AddSignedInUserAsync(Roles.HROfficer);
        var hrManager = await AddUserAsync(Roles.HRManager);
        var manager = await AddUserAsync(Roles.DepartmentManager);
        var user = await AddUserAsync(Roles.Employee);
        var home = await database.AddHomeAsync();
        var managerId = await database.AddEmployeeAsync(home, userId: manager.Id);
        var end = Today.AddDays(ContractEnds.NoticeDays);
        var employee = await database.AddEmployeeAsync(home, managerId, user.Id, firstName: "Dana", contractEndDate: end);

        await ScanAsync();
        await ScanAsync();

        var sent = await RecipientsAsync(employee);
        Assert.Single(sent, officer.Id);
        Assert.Single(sent, hrManager.Id);
        Assert.DoesNotContain(manager.Id, sent);
        Assert.DoesNotContain(user.Id, sent);

        Assert.Contains(
            $"Dana User's contract end date is {end.ToShortText()}. Please renew the contract or end the service.",
            await HtmlAsync(await officerClient.GetAsync("/Notifications")));
        await using var db = database.CreateContext();
        var id = await db.Notifications.Where(n => n.RecipientUserId == officer.Id && n.RelatedId == employee).Select(n => n.Id).SingleAsync();
        var opened = await PostFormAsync(officerClient, "/Notifications", $"/Notifications/Open/{id}", []);
        Assert.Equal($"/Employees/Details/{employee}", opened.Headers.Location?.OriginalString);
    }

    [DatabaseFact]
    public async Task OnlyContractsThatNeedADecision_AreFound()
    {
        await AddUserAsync(Roles.HROfficer);
        var home = await database.AddHomeAsync();
        var later = await database.AddEmployeeAsync(home, contractEndDate: Today.AddDays(ContractEnds.NoticeDays + 1));
        var permanent = await database.AddEmployeeAsync(home);
        var left = await database.AddEmployeeAsync(home, contractEndDate: Today.AddDays(5));
        await database.EndServiceAsync(left);
        var deleted = await database.AddEmployeeAsync(home, contractEndDate: Today.AddDays(5));
        await database.DeleteEmployeeAsync(deleted);
        var over = await database.AddEmployeeAsync(home, contractEndDate: Today.AddDays(-3));
        var suspended = await database.AddEmployeeAsync(home, status: EmploymentStatus.Suspended, contractEndDate: Today.AddDays(5));

        await ScanAsync();

        foreach (var id in new[] { later, permanent, left, deleted })
        {
            Assert.Empty(await RecipientsAsync(id));
        }

        Assert.NotEmpty(await RecipientsAsync(over));
        Assert.NotEmpty(await RecipientsAsync(suspended));
    }

    [DatabaseFact]
    public async Task RenewedContract_IsNotifiedAgain_BeforeItsNewDate()
    {
        var officer = await AddUserAsync(Roles.HROfficer);
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync(), contractEndDate: Today.AddDays(5));
        await ScanAsync();

        await using (var db = database.CreateContext())
        {
            (await db.Employees.SingleAsync(e => e.Id == employee)).RenewContract(Today.AddDays(20));
            await db.SaveChangesAsync();
        }

        await ScanAsync();

        Assert.Equal(2, (await RecipientsAsync(employee)).Count(id => id == officer.Id));
    }

    [DatabaseFact]
    public async Task HrUser_IsNotNotifiedOfTheirOwnContract()
    {
        var owner = await AddUserAsync(Roles.HRManager);
        var colleague = await AddUserAsync(Roles.HROfficer);
        var employee = await database.AddEmployeeAsync(
            await database.AddHomeAsync(), userId: owner.Id, contractEndDate: Today.AddDays(5));

        await ScanAsync();

        var sent = await RecipientsAsync(employee);
        Assert.Contains(colleague.Id, sent);
        Assert.DoesNotContain(owner.Id, sent);
    }

    private async Task ScanAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ContractEnds>().NotifyAllAsync(CancellationToken.None);
    }

    private async Task<List<string>> RecipientsAsync(int employeeId)
    {
        await using var db = database.CreateContext();
        return await db.Notifications
            .Where(n => n.MessageKey == NotificationKeys.ContractEnding && n.RelatedId == employeeId)
            .Select(n => n.RecipientUserId)
            .ToListAsync();
    }
}
