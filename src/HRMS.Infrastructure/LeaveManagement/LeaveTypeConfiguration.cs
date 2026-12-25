using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveTypeConfiguration : IEntityTypeConfiguration<LeaveType>
{
    public void Configure(EntityTypeBuilder<LeaveType> builder)
    {
        builder.Property(t => t.NameEn).HasMaxLength(LeaveType.NameMaxLength);
        builder.Property(t => t.NameAr).HasMaxLength(LeaveType.NameMaxLength);

        builder.HasIndex(t => t.NameEn).IsUnique().HasFilter(EntityTypeBuilderExtensions.NotDeletedFilter);

        builder.HasAuditColumns().HasSoftDeleteColumns().HasRowVersion();
    }
}
