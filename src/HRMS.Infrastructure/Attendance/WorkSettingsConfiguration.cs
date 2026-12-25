using HRMS.Domain.Attendance;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Attendance;

internal sealed class WorkSettingsConfiguration : IEntityTypeConfiguration<WorkSettings>
{
    public void Configure(EntityTypeBuilder<WorkSettings> builder)
    {
        builder.ToTable("WorkSettings", t =>
        {
            t.HasCheckConstraint("CK_WorkSettings_Hours", "[WorkEnd] > [WorkStart]");
            t.HasCheckConstraint("CK_WorkSettings_LateGrace", $"[LateGraceMinutes] BETWEEN 0 AND {WorkSettings.MaxLateGraceMinutes}");
            t.HasCheckConstraint("CK_WorkSettings_EarlyArrival", $"[EarlyArrivalMinutes] BETWEEN 0 AND {WorkSettings.MaxEarlyArrivalMinutes}");
        });

        // Flags such as Friday | Saturday are stored as one number (32 + 64 = 96).
        builder.Property(s => s.WeekendDays).HasConversion<int>();

        builder.HasAuditColumns().HasRowVersion();
    }
}
