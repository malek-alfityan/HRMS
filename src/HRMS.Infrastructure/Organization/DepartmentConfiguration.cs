using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Organization;

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("Departments", t => t.HasCheckConstraint(
            "CK_Departments_MaxLeavePercent", "[MaxLeavePercent] BETWEEN 1 AND 100"));

        builder.Property(d => d.Code).HasMaxLength(Department.CodeMaxLength);
        builder.Property(d => d.NameEn).HasMaxLength(Department.NameMaxLength);
        builder.Property(d => d.NameAr).HasMaxLength(Department.NameMaxLength);
        builder.Property(d => d.Description).HasMaxLength(Department.DescriptionMaxLength);

        // A code can be used again after its department was deleted by mistake.
        builder.HasIndex(d => d.Code).IsUnique().HasFilter(EntityTypeBuilderExtensions.NotDeletedFilter);

        // Real foreign key across modules, without a navigation property in the Domain.
        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(d => d.ManagerEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasAuditColumns().HasSoftDeleteColumns();
    }
}
