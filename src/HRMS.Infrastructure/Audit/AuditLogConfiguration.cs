using HRMS.Domain.Audit;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HRMS.Infrastructure.Audit;

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.Property(a => a.ActorUserId).HasMaxLength(AuditLog.UserIdMaxLength);
        builder.Property(a => a.Action).HasMaxLength(AuditLog.ActionMaxLength);
        builder.Property(a => a.EntityName).HasMaxLength(AuditLog.EntityNameMaxLength);
        builder.Property(a => a.EntityId).HasMaxLength(AuditLog.EntityIdMaxLength);
        builder.Property(a => a.CorrelationId).HasMaxLength(AuditLog.CorrelationIdMaxLength);
        builder.Property(a => a.Outcome).AsText();
        builder.Property(a => a.Source).AsText();

        // No foreign keys on purpose: entries must survive when the record or the user is gone.
        builder.HasIndex(a => a.OccurredAtUtc);
        builder.HasIndex(a => new { a.EntityName, a.EntityId });
    }
}
