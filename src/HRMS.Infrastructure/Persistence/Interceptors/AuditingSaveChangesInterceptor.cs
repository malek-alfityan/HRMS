using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Domain.Audit;
using HRMS.Domain.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace HRMS.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Runs just before every SaveChanges:
/// 1. A delete of a soft-deletable row becomes an update that sets IsDeleted, DeletedAtUtc and DeletedByUserId.
/// 2. Created/Updated columns are filled for auditable rows.
/// 3. Any change or delete of an AuditLog row is refused (the audit log is append-only).
/// 4. Every change to a business record is written to the audit log, in the same transaction as the change:
///    either both are saved or neither is.
/// So no use case can forget these rules.
/// </summary>
public sealed class AuditingSaveChangesInterceptor(
    ICurrentUser currentUser,
    IAuditContext auditContext,
    TimeProvider timeProvider)
    : SaveChangesInterceptor
{
    // State of the save that is running now. The interceptor is scoped like its DbContext, so it is never shared.
    private readonly List<AuditDraft> _newRecords = [];
    private readonly List<AuditLog> _unsavedLogs = [];
    private IDbContextTransaction? _ownTransaction;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } db && Prepare(db))
        {
            _ownTransaction = db.Database.BeginTransaction();
        }

        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } db && Prepare(db))
        {
            _ownTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        _unsavedLogs.Clear();

        if (eventData.Context is { } db && AddLogsForNewRecords(db))
        {
            db.SaveChanges(); // Runs this interceptor again, which finds only audit entries and adds nothing.

            _ownTransaction?.Commit();
            _ownTransaction?.Dispose();
            _ownTransaction = null;
        }

        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        _unsavedLogs.Clear();

        if (eventData.Context is { } db && AddLogsForNewRecords(db))
        {
            await db.SaveChangesAsync(cancellationToken); // See SavedChanges.

            if (_ownTransaction is not null)
            {
                await _ownTransaction.CommitAsync(cancellationToken);
                await _ownTransaction.DisposeAsync();
                _ownTransaction = null;
            }
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        Abandon(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Abandon(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        Abandon(eventData.Context);
        base.SaveChangesCanceled(eventData);
    }

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Abandon(eventData.Context);
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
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

    /// <summary>
    /// Applies the rules and adds the audit entries whose record already has an id.
    /// A new record gets its id only when it is inserted, so its entry needs a second save.
    /// </summary>
    /// <returns>True when that second save needs a transaction that nobody has opened yet.</returns>
    private bool Prepare(DbContext db)
    {
        ApplyRules(db.ChangeTracker, currentUser.UserId, timeProvider.GetUtcNow().UtcDateTime);

        foreach (var draft in AuditTrail.Collect(db.ChangeTracker))
        {
            if (draft.IsNewRecord)
            {
                _newRecords.Add(draft);
            }
            else
            {
                AddLog(db, draft);
            }
        }

        return _newRecords.Count > 0 && db.Database.CurrentTransaction is null;
    }

    private bool AddLogsForNewRecords(DbContext db)
    {
        if (_newRecords.Count == 0)
        {
            return false;
        }

        foreach (var draft in _newRecords)
        {
            AddLog(db, draft);
        }

        _newRecords.Clear();
        return true;
    }

    private void AddLog(DbContext db, AuditDraft draft)
    {
        var log = AuditLog.Record(
            currentUser.UserId,
            draft.Action,
            draft.EntityName,
            draft.EntityId,
            timeProvider.GetUtcNow().UtcDateTime,
            AuditOutcome.Success,
            auditContext.Source,
            auditContext.CorrelationId,
            draft.ChangesJson);

        db.Add(log);
        _unsavedLogs.Add(log);
    }

    /// <summary>The save failed: undo it, and drop its audit entries so a retry does not write them twice.</summary>
    private void Abandon(DbContext? db)
    {
        foreach (var log in _unsavedLogs)
        {
            db!.Entry(log).State = EntityState.Detached;
        }

        _unsavedLogs.Clear();
        _newRecords.Clear();

        _ownTransaction?.Dispose(); // Disposing without a commit rolls back.
        _ownTransaction = null;
    }

    // The Domain setters are private, so the values are written through EF's change tracker.
    private static void Set(EntityEntry entry, string propertyName, object? value) =>
        entry.Property(propertyName).CurrentValue = value;
}
