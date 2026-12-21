using HRMS.Domain.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Organization;

internal sealed class PositionConfiguration : IEntityTypeConfiguration<Position>
{
    public void Configure(EntityTypeBuilder<Position> builder)
    {
        builder.Property(p => p.Code).HasMaxLength(Position.CodeMaxLength);
        builder.Property(p => p.TitleEn).HasMaxLength(Position.TitleMaxLength);
        builder.Property(p => p.TitleAr).HasMaxLength(Position.TitleMaxLength);
        builder.Property(p => p.Description).HasMaxLength(Position.DescriptionMaxLength);
        builder.Property(p => p.Grade).HasMaxLength(Position.GradeMaxLength);

        builder.HasIndex(p => p.Code).IsUnique().HasFilter(EntityTypeBuilderExtensions.NotDeletedFilter);

        builder.HasOne<Department>()
            .WithMany()
            .HasForeignKey(p => p.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasAuditColumns().HasSoftDeleteColumns();
    }
}
