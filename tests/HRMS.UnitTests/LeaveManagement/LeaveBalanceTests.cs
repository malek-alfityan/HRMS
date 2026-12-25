using HRMS.Domain.Common;
using HRMS.Domain.LeaveManagement;

namespace HRMS.UnitTests.LeaveManagement;

public class LeaveBalanceTests
{
    [Fact]
    public void RemainingDays_IsEntitledPlusCarriedMinusUsed()
    {
        var balance = LeaveBalance.Create(1, 1, 2026, entitledDays: 14, carriedOverDays: 3.5m);

        balance.Deduct(5);

        Assert.Equal(12.5m, balance.RemainingDays);
    }

    [Fact]
    public void Deduct_RejectsMoreThanRemaining()
    {
        var balance = LeaveBalance.Create(1, 1, 2026, 3);

        Assert.Throws<DomainException>(() => balance.Deduct(4));
    }

    [Fact]
    public void Deduct_RejectsZero()
    {
        var balance = LeaveBalance.Create(1, 1, 2026, 3);

        Assert.Throws<DomainException>(() => balance.Deduct(0));
    }

    [Theory]
    [InlineData(0, 14)]
    [InlineData(3, 14)] // Only carried over days were used.
    [InlineData(10, 8)]
    [InlineData(18, 0)]
    public void UnusedEntitledDays_UseTheCarriedOverDaysFirst(int used, int expected)
    {
        var balance = LeaveBalance.Create(1, 1, 2026, 14, carriedOverDays: 4);
        if (used > 0)
        {
            balance.Deduct(used);
        }

        Assert.Equal(expected, balance.UnusedEntitledDays);
    }

    [Fact]
    public void CompleteAfterProbation_WorksOnceAndKeepsUsedDays()
    {
        var balance = LeaveBalance.Create(1, 1, 2026, 3.5m, isLimitedByProbation: true);
        balance.Deduct(2);

        balance.CompleteAfterProbation(14);

        Assert.Equal((14m, 12m), (balance.EntitledDays, balance.RemainingDays));
        Assert.Throws<DomainException>(() => balance.CompleteAfterProbation(21));
    }

    [Fact]
    public void Create_RejectsNegativeEntitlement()
    {
        Assert.Throws<DomainException>(() => LeaveBalance.Create(1, 1, 2026, -1));
    }

    [Fact]
    public void Return_GivesBackOnlyDaysThatWereUsed()
    {
        var balance = LeaveBalance.Create(1, 1, 2026, 14);
        balance.Deduct(5);

        balance.Return(3);

        Assert.Equal((2m, 12m), (balance.UsedDays, balance.RemainingDays));
        Assert.Throws<DomainException>(() => balance.Return(3));
        Assert.Throws<DomainException>(() => balance.Return(0));
    }
}
