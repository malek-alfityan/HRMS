using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.LeaveManagement;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>
/// Generating around the end of the year, with a clock that the test moves. The years are far away, so the balances of
/// other tests stay as they are. The pages are tested in LeaveBalancePagesTests.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class LeaveBalanceGenerationTests(TestDatabase database)
{
    [DatabaseFact]
    public async Task NextYear_CanBeChosenFromDecember()
    {
        await using var db = database.CreateContext();

        Assert.Equal([2041], At(db, new(2041, 11, 30)).Years);
        Assert.Equal([2041, 2042], At(db, new(2041, 12, 1)).Years);
        Assert.Equal([2042], At(db, new(2042, 1, 1)).Years);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => At(db, new(2041, 11, 30)).PlanAsync(2042));
    }

    [DatabaseFact]
    public async Task CarriedOverDays_AreAddedInTheNewYear_AndCorrectedLater()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync();
        await GenerateAsync(new(2051, 12, 20), 2051);

        await GenerateAsync(new(2051, 12, 20), 2052);
        Assert.Equal((14m, 0m), await BalanceAsync(employee, type, 2052)); // 2051 is not over yet.

        await ChangeAsync(employee, type, 2051, b => b.Deduct(12));
        await ChangeAsync(employee, type, 2052, b => b.Deduct(3)); // Approved leave in January.
        var change = await GenerateAsync(new(2052, 1, 1), 2052, employee);
        Assert.Equal((14m, 2m, 14m, 0m), (change!.EntitledDays, change.CarriedOverDays, change.DaysBefore, change.CarriedOverBefore));
        Assert.Equal((14m, 2m), await BalanceAsync(employee, type, 2052));

        // A day of last year comes back, for example because of a holiday that was added late.
        await ChangeAsync(employee, type, 2051, b => b.Return(1));
        await GenerateAsync(new(2052, 1, 10), 2052);
        Assert.Equal((14m, 3m), await BalanceAsync(employee, type, 2052));

        Assert.Null(await GenerateAsync(new(2052, 1, 10), 2052, employee)); // Complete.
    }

    [DatabaseFact]
    public async Task CarriedOverDays_ThatWereAlreadyUsed_Stay()
    {
        var employee = await database.AddEmployeeAsync(await database.AddHomeAsync());
        var type = await AddTypeAsync();
        await using (var db = database.CreateContext())
        {
            var lastYear = LeaveBalance.Create(employee, type, 2061, 14);
            lastYear.Deduct(13);
            var thisYear = LeaveBalance.Create(employee, type, 2062, 14, carriedOverDays: 4);
            thisYear.Deduct(17);
            db.LeaveBalances.AddRange(lastYear, thisYear);
            await db.SaveChangesAsync();
        }

        await GenerateAsync(new(2062, 2, 1), 2062);

        Assert.Equal((14m, 3m), await BalanceAsync(employee, type, 2062)); // One would leave a balance below zero.
    }

    /// <summary>Opens the summary and confirms it.</summary>
    /// <returns>The line of the employee; null when there is none.</returns>
    private async Task<LeaveBalanceChange?> GenerateAsync(DateOnly today, int year, int employeeId = 0)
    {
        await using var db = database.CreateContext();
        var generation = At(db, today);
        var plan = await generation.PlanAsync(year);
        await generation.GenerateAsync(year, plan.Checksum);
        return plan.Changes.SingleOrDefault(c => c.EmployeeId == employeeId && c.LeaveType.StartsWith(TypePrefix, StringComparison.Ordinal));
    }

    private const string TypePrefix = "Year end ";

    private async Task<int> AddTypeAsync()
    {
        await using var db = database.CreateContext();
        await db.LeaveTypes.Where(t => t.NameEn.StartsWith(TypePrefix)).ExecuteUpdateAsync(set => set.SetProperty(t => t.IsActive, false));
        var type = LeaveType.Create($"{TypePrefix}{TestData.UniqueCode()}", null, true, true, 14, false, carriesOver: true);
        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync();
        return type.Id;
    }

    private async Task ChangeAsync(int employee, int type, int year, Action<LeaveBalance> change)
    {
        await using var db = database.CreateContext();
        change(await db.LeaveBalances.SingleAsync(b => b.EmployeeId == employee && b.LeaveTypeId == type && b.Year == year));
        await db.SaveChangesAsync();
    }

    private async Task<(decimal Entitled, decimal CarriedOver)> BalanceAsync(int employee, int type, int year)
    {
        await using var db = database.CreateContext();
        var balance = await db.LeaveBalances.SingleAsync(b => b.EmployeeId == employee && b.LeaveTypeId == type && b.Year == year);
        return (balance.EntitledDays, balance.CarriedOverDays);
    }

    private static LeaveBalanceGeneration At(Infrastructure.Persistence.HrmsDbContext db, DateOnly today) =>
        new(db, new CompanyClock(new FixedTime(today), TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman")));

    private sealed class FixedTime(DateOnly today) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);
    }
}
