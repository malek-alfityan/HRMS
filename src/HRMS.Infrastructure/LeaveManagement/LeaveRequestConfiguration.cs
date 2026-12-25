using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveRequestConfiguration : IEntityTypeConfiguration<LeaveRequest>
{
    public void Configure(EntityTypeBuilder<LeaveRequest> builder)
    {
        builder.ToTable("LeaveRequests", t =>
        {
            t.HasCheckConstraint("CK_LeaveRequests_Dates", "[EndDate] >= [StartDate]");
            t.HasCheckConstraint("CK_LeaveRequests_WorkingDays", "[WorkingDays] >= 0");
        });

        builder.Property(r => r.Status).AsText();
        builder.Property(r => r.Reason).HasMaxLength(LeaveRequest.ReasonMaxLength);
        builder.Ignore(r => r.CanBeChangedByOwner);

        builder.HasIndex(r => new { r.EmployeeId, r.StartDate });
        builder.HasIndex(r => r.Status);

        builder.HasOne<Employee>().WithMany().HasForeignKey(r => r.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LeaveType>().WithMany().HasForeignKey(r => r.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(r => r.Approvals)
            .WithOne()
            .HasForeignKey(a => a.LeaveRequestId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(r => r.Approvals).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Two managers clicking at the same moment: the second save fails instead of overwriting.
        builder.HasAuditColumns().HasRowVersion();
    }
}
