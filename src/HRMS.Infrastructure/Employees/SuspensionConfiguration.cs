using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Employees;

internal sealed class SuspensionConfiguration : IEntityTypeConfiguration<Suspension>
{
    public void Configure(EntityTypeBuilder<Suspension> builder)
    {
        builder.ToTable("Suspensions", t =>
        {
            t.HasCheckConstraint("CK_Suspensions_PlannedLastDay", "[PlannedLastDay] IS NULL OR [PlannedLastDay] >= [StartDate]");
            t.HasCheckConstraint("CK_Suspensions_EndedOn", "[EndedOn] IS NULL OR [EndedOn] >= [StartDate]");
        });

        builder.Property(s => s.StatusBefore).AsText();
        builder.Ignore(s => s.IsCurrent);

        builder.HasIndex(s => new { s.EmployeeId, s.StartDate });

        // At most one suspension at a time.
        builder.HasIndex(s => s.EmployeeId)
            .IsUnique()
            .HasFilter("[EndedOn] IS NULL")
            .HasDatabaseName("IX_Suspensions_OneCurrentPerEmployee");

        builder.HasAuditColumns();
    }
}
