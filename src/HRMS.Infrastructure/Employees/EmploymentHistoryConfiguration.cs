using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmploymentHistoryConfiguration : IEntityTypeConfiguration<EmploymentHistory>
{
    public void Configure(EntityTypeBuilder<EmploymentHistory> builder)
    {
        builder.ToTable("EmploymentHistory", t => t.HasCheckConstraint(
            "CK_EmploymentHistory_Dates", "[EndDate] IS NULL OR [EndDate] >= [StartDate]"));

        builder.Property(h => h.ChangeReason).AsText();
        builder.Ignore(h => h.IsCurrent);

        builder.HasIndex(h => new { h.EmployeeId, h.StartDate });

        builder.HasOne<Department>().WithMany().HasForeignKey(h => h.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Position>().WithMany().HasForeignKey(h => h.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Employee>().WithMany().HasForeignKey(h => h.ManagerEmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}
