using HRMS.Application.Audit.Contracts;
using HRMS.Domain.Audit;
using HRMS.Infrastructure.Persistence;
using HRMS.Infrastructure.Persistence.Interceptors;

namespace HRMS.Infrastructure.Audit;

internal sealed class AuditLogger(HrmsDbContext db, IAuditContext auditContext, TimeProvider timeProvider) : IAuditLogger
{
    public async Task RecordAsync(
        string action,
        string entityName,
        string? entityId,
        string? actorUserId,
        AuditOutcome outcome,
        IReadOnlyList<AuditChange>? changes = null,
        CancellationToken cancellationToken = default)
    {
        db.AuditLogs.Add(AuditLog.Record(
            actorUserId,
            action,
            entityName,
            entityId,
            timeProvider.GetUtcNow().UtcDateTime,
            outcome,
            auditContext.Source,
            auditContext.CorrelationId,
            changes is null ? null : AuditTrail.ToJson(changes)));

        await db.SaveChangesAsync(cancellationToken);
    }
}
