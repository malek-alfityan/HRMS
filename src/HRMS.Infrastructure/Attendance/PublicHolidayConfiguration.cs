using HRMS.Domain.Attendance;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Attendance;

internal sealed class PublicHolidayConfiguration : IEntityTypeConfiguration<PublicHoliday>
{
    public void Configure(EntityTypeBuilder<PublicHoliday> builder)
    {
        builder.Property(h => h.NameEn).HasMaxLength(PublicHoliday.NameMaxLength);
        builder.Property(h => h.NameAr).HasMaxLength(PublicHoliday.NameMaxLength);
        builder.Property(h => h.Source).AsText();

        builder.HasIndex(h => h.Date).IsUnique();

        builder.HasAuditColumns();
    }
}
