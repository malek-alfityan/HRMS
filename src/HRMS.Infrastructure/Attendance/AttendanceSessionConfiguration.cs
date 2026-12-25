using HRMS.Domain.Attendance;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Attendance;

internal sealed class AttendanceSessionConfiguration : IEntityTypeConfiguration<AttendanceSession>
{
    public void Configure(EntityTypeBuilder<AttendanceSession> builder)
    {
        builder.ToTable("AttendanceSessions", t => t.HasCheckConstraint(
            "CK_AttendanceSessions_CheckOut", "[CheckOutUtc] IS NULL OR [CheckOutUtc] > [CheckInUtc]"));

        builder.Property(s => s.Status).AsText();
        builder.Property(s => s.Source).AsText();
        builder.Property(s => s.CorrectionReason).HasMaxLength(AttendanceSession.CorrectionReasonMaxLength);
        builder.Ignore(s => s.Duration);

        builder.HasIndex(s => new { s.EmployeeId, s.WorkDate });

        // At most one open session per employee: a double click on "check in" cannot create two.
        builder.HasIndex(s => s.EmployeeId)
            .IsUnique()
            .HasFilter("[Status] = 'Open'")
            .HasDatabaseName("IX_AttendanceSessions_OneOpenPerEmployee");

        builder.HasOne<Employee>().WithMany().HasForeignKey(s => s.EmployeeId).OnDelete(DeleteBehavior.Restrict);

        // The employee checks out while HR corrects the same session: the second save fails instead of overwriting.
        builder.HasAuditColumns().HasRowVersion();
    }
}
