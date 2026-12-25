using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveBalanceConfiguration : IEntityTypeConfiguration<LeaveBalance>
{
    public void Configure(EntityTypeBuilder<LeaveBalance> builder)
    {
        builder.ToTable("LeaveBalances", t =>
        {
            t.HasCheckConstraint("CK_LeaveBalances_Days", "[EntitledDays] >= 0 AND [CarriedOverDays] >= 0 AND [UsedDays] >= 0");
            t.HasCheckConstraint("CK_LeaveBalances_NotOverused", "[UsedDays] <= [EntitledDays] + [CarriedOverDays]");
        });

        // Up to 999.99 days, enough for prorated balances such as 3.5.
        builder.Property(b => b.EntitledDays).HasPrecision(5, 2);
        builder.Property(b => b.CarriedOverDays).HasPrecision(5, 2);
        builder.Property(b => b.UsedDays).HasPrecision(5, 2);
        builder.Ignore(b => b.RemainingDays);
        builder.Ignore(b => b.UnusedEntitledDays);

        // One balance per employee, leave type and year; also stops "generate balances" running twice.
        builder.HasIndex(b => new { b.EmployeeId, b.LeaveTypeId, b.Year }).IsUnique();

        builder.HasOne<Employee>().WithMany().HasForeignKey(b => b.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LeaveType>().WithMany().HasForeignKey(b => b.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);

        builder.HasAuditColumns().HasRowVersion();
    }
}
