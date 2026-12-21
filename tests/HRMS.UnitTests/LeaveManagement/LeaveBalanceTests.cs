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

    [Fact]
    public void Create_RejectsNegativeEntitlement()
    {
        Assert.Throws<DomainException>(() => LeaveBalance.Create(1, 1, 2026, -1));
    }
}
