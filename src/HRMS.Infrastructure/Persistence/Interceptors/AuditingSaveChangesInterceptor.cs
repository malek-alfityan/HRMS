using HRMS.Application.Common;
using HRMS.Domain.Audit;
using HRMS.Domain.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HRMS.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Runs just before every SaveChanges:
/// 1. A delete of a soft-deletable row becomes an update that sets IsDeleted, DeletedAtUtc and DeletedByUserId.
/// 2. Created/Updated columns are filled for auditable rows.
/// 3. Any change or delete of an AuditLog row is refused (the audit log is append-only).
/// So no use case can forget these rules.
/// </summary>
public sealed class AuditingSaveChangesInterceptor(ICurrentUser currentUser, TimeProvider timeProvider)
    : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            ApplyRules(eventData.Context.ChangeTracker, currentUser.UserId, timeProvider.GetUtcNow().UtcDateTime);
        }

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            ApplyRules(eventData.Context.ChangeTracker, currentUser.UserId, timeProvider.GetUtcNow().UtcDateTime);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>The rules themselves, separate from EF's hooks so they can be tested without a database.</summary>
    public static void ApplyRules(ChangeTracker changeTracker, string? userId, DateTime utcNow)
    {
        // ToList: the loop changes entry states, which would otherwise break the enumeration.
        foreach (var entry in changeTracker.Entries().ToList())
        {
            if (entry.Entity is AuditLog && entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("Audit log entries cannot be changed or deleted.");
            }

            if (entry.Entity is ISoftDeletable && entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                Set(entry, nameof(ISoftDeletable.IsDeleted), true);
                Set(entry, nameof(ISoftDeletable.DeletedAtUtc), utcNow);
                Set(entry, nameof(ISoftDeletable.DeletedByUserId), userId);
            }

            if (entry.Entity is AuditableEntity)
            {
                if (entry.State == EntityState.Added)
                {
                    Set(entry, nameof(AuditableEntity.CreatedAtUtc), utcNow);
                    Set(entry, nameof(AuditableEntity.CreatedByUserId), userId);
                }
                else if (entry.State == EntityState.Modified)
                {
                    Set(entry, nameof(AuditableEntity.UpdatedAtUtc), utcNow);
                    Set(entry, nameof(AuditableEntity.UpdatedByUserId), userId);
                }
            }
        }
    }

    // The Domain setters are private, so the values are written through EF's change tracker.
    private static void Set(EntityEntry entry, string propertyName, object? value) =>
        entry.Property(propertyName).CurrentValue = value;
}
