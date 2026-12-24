using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

using HRMS.Application.Audit.Contracts;
using HRMS.Domain.Attendance;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HRMS.Infrastructure.Persistence.Interceptors;

/// <summary>A change found before saving. The record's id is read later, because a new record has none yet.</summary>
internal sealed record AuditDraft(EntityEntry Entry, string Action, string? ChangesJson)
{
    public bool IsNewRecord { get; } = Entry.State == EntityState.Added;

    public string EntityName => Entry.Metadata.ClrType.Name;

    public string EntityId => Entry.Property(nameof(Entity.Id)).CurrentValue!.ToString()!;
}

/// <summary>
/// Reads EF's change tracker and describes every change to a business record (any AuditableEntity):
/// what happened, and the old and new value of each changed field.
/// Login accounts are not AuditableEntity, so password hashes and security stamps can never end up here.
/// </summary>
internal static class AuditTrail
{
    /// <summary>Written instead of a private value: the log shows that the field changed, not what it contains.</summary>
    public const string HiddenValue = "[hidden]";

    // Already told by the entry itself (who, when, "Deleted"), or by the database.
    private static readonly HashSet<string> SkippedFields =
    [
        nameof(Entity.Id),
        nameof(AuditableEntity.CreatedAtUtc),
        nameof(AuditableEntity.CreatedByUserId),
        nameof(AuditableEntity.UpdatedAtUtc),
        nameof(AuditableEntity.UpdatedByUserId),
        nameof(ISoftDeletable.IsDeleted),
        nameof(ISoftDeletable.DeletedAtUtc),
        nameof(ISoftDeletable.DeletedByUserId),
        EntityTypeBuilderExtensions.RowVersion,
    ];

    // Personal details and free text that may hold private information, such as a medical reason.
    private static readonly HashSet<(Type Entity, string Field)> HiddenFields =
    [
        (typeof(Employee), nameof(Employee.Phone)),
        (typeof(Employee), nameof(Employee.SuspensionReason)),
        (typeof(Employee), nameof(Employee.TerminationNote)),
        (typeof(AttendanceSession), nameof(AttendanceSession.CorrectionReason)),
        (typeof(LeaveRequest), nameof(LeaveRequest.Reason)),
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        // Keeps Arabic names readable in the database instead of \u0627 codes.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>Changes described by the caller, in the same form as the ones found here.</summary>
    public static string ToJson(IEnumerable<AuditChange> changes) =>
        JsonSerializer.Serialize(changes.ToDictionary(c => c.Field, c => new FieldChange(c.Old, c.New)), JsonOptions);

    /// <summary>Call it before saving, while EF still knows the old values.</summary>
    public static List<AuditDraft> Collect(ChangeTracker changeTracker)
    {
        var drafts = new List<AuditDraft>();

        foreach (var entry in changeTracker.Entries<AuditableEntity>())
        {
            var verb = VerbFor(entry);
            if (verb is null)
            {
                continue;
            }

            var changes = ChangedFields(entry);
            if (verb == "Updated" && changes.Count == 0)
            {
                continue; // Saved without changing anything.
            }

            drafts.Add(new AuditDraft(
                entry,
                $"{entry.Metadata.ClrType.Name}.{verb}",
                changes.Count == 0 ? null : JsonSerializer.Serialize(changes, JsonOptions)));
        }

        return drafts;
    }

    private static string? VerbFor(EntityEntry entry) => entry.State switch
    {
        EntityState.Added => "Created",
        EntityState.Deleted => "Deleted",
        EntityState.Modified when entry.Entity is ISoftDeletable => SoftDeleteVerb(entry),
        EntityState.Modified => "Updated",
        _ => null,
    };

    private static string SoftDeleteVerb(EntityEntry entry)
    {
        var isDeleted = entry.Property(nameof(ISoftDeletable.IsDeleted));

        return (isDeleted.OriginalValue, isDeleted.CurrentValue) switch
        {
            (false, true) => "Deleted",
            (true, false) => "Restored",
            _ => "Updated",
        };
    }

    private static SortedDictionary<string, FieldChange> ChangedFields(EntityEntry entry)
    {
        var changes = new SortedDictionary<string, FieldChange>(StringComparer.Ordinal);

        foreach (var property in entry.Properties.Where(p => !SkippedFields.Contains(p.Metadata.Name)))
        {
            var oldValue = entry.State == EntityState.Added ? null : property.OriginalValue;
            var newValue = entry.State == EntityState.Deleted ? null : property.CurrentValue;

            if (Equals(oldValue, newValue))
            {
                continue;
            }

            var hidden = HiddenFields.Contains((entry.Metadata.ClrType, property.Metadata.Name));
            changes[property.Metadata.Name] = new FieldChange(Display(oldValue, hidden), Display(newValue, hidden));
        }

        return changes;
    }

    private static object? Display(object? value, bool hidden) => value switch
    {
        null => null,
        _ when hidden => HiddenValue,
        Enum => value.ToString(), // "Active" instead of 1, the same text as in the tables.
        _ => value,
    };

    // Lower-case names on purpose: they are the JSON keys.
    private sealed record FieldChange(object? old, object? @new);
}
