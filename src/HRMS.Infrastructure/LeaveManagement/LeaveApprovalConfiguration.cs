using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveApprovalConfiguration : IEntityTypeConfiguration<LeaveApproval>
{
    public void Configure(EntityTypeBuilder<LeaveApproval> builder)
    {
        builder.Property(a => a.Stage).AsText();
        builder.Property(a => a.Decision).AsText();
        builder.Property(a => a.Comment).HasMaxLength(LeaveApproval.CommentMaxLength);

        // One decision per stage: a request cannot be approved twice by the manager or by HR.
        builder.HasIndex(a => new { a.LeaveRequestId, a.Stage }).IsUnique();

        builder.HasOne<Employee>().WithMany().HasForeignKey(a => a.ApproverEmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}
