using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees", t =>
        {
            t.HasCheckConstraint("CK_Employees_EndDate", "[EndDate] IS NULL OR [EndDate] >= [HireDate]");
            t.HasCheckConstraint("CK_Employees_ContractEndDate", "[ContractEndDate] IS NULL OR [ContractEndDate] > [HireDate]");
        });

        builder.Property(e => e.EmployeeNumber).HasMaxLength(Employee.EmployeeNumberMaxLength);
        builder.Property(e => e.FirstNameEn).HasMaxLength(Employee.NameMaxLength);
        builder.Property(e => e.LastNameEn).HasMaxLength(Employee.NameMaxLength);
        builder.Property(e => e.FirstNameAr).HasMaxLength(Employee.NameMaxLength);
        builder.Property(e => e.LastNameAr).HasMaxLength(Employee.NameMaxLength);
        builder.Property(e => e.WorkEmail).HasMaxLength(Employee.WorkEmailMaxLength);
        builder.Property(e => e.Phone).HasMaxLength(Employee.PhoneMaxLength);
        builder.Property(e => e.WorkLocation).HasMaxLength(Employee.WorkLocationMaxLength);
        builder.Property(e => e.PhotoPath).HasMaxLength(Employee.PhotoPathMaxLength);
        builder.Property(e => e.IdentityUserId).HasMaxLength(Employee.IdentityUserIdMaxLength);
        builder.Property(e => e.SuspensionReason).HasMaxLength(Employee.ReasonMaxLength);
        builder.Property(e => e.TerminationNote).HasMaxLength(Employee.ReasonMaxLength);
        builder.Property(e => e.EmploymentStatus).AsText();
        builder.Property(e => e.EmploymentType).AsText();
        builder.Property(e => e.TerminationReason).HasConversion<string>().HasMaxLength(EntityTypeBuilderExtensions.EnumMaxLength);

        // Employee numbers are never reused, so this index includes deleted employees on purpose.
        builder.HasIndex(e => e.EmployeeNumber).IsUnique();
        builder.HasIndex(e => e.WorkEmail).IsUnique().HasFilter(WorkEmailRule.IndexFilter);

        // One login account belongs to at most one employee.
        builder.HasIndex(e => e.IdentityUserId).IsUnique().HasFilter("[IdentityUserId] IS NOT NULL");
        builder.HasOne<ApplicationUser>()
            .WithOne()
            .HasForeignKey<Employee>(e => e.IdentityUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Department>().WithMany().HasForeignKey(e => e.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Position>().WithMany().HasForeignKey(e => e.PositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Employee>().WithMany().HasForeignKey(e => e.ManagerEmployeeId).OnDelete(DeleteBehavior.Restrict);

        // History rows are reached only through the employee (the private _history list).
        builder.HasMany(e => e.History)
            .WithOne()
            .HasForeignKey(h => h.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(e => e.History).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(e => e.Suspensions)
            .WithOne()
            .HasForeignKey(s => s.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(e => e.Suspensions).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasAuditColumns().HasSoftDeleteColumns().HasRowVersion();
    }
}
