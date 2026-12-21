using HRMS.Domain.Common;

namespace HRMS.Domain.Audit;

/// <summary>
/// One entry of the official audit trail (FR-08): who did what, to which record, when, and what changed.
/// Append-only: there is no method that changes an entry, and Infrastructure refuses updates and deletes.
/// EntityId is text and has no foreign key on purpose, so the entry stays when the record is deleted.
/// Never put passwords, tokens or secrets in ChangesJson.
/// </summary>
public sealed class AuditLog : Entity
{
    public const int UserIdMaxLength = 450;
    public const int ActionMaxLength = 100;
    public const int EntityNameMaxLength = 100;
    public const int EntityIdMaxLength = 50;
    public const int CorrelationIdMaxLength = 100;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private AuditLog(
        string? actorUserId,
        string action,
        string entityName,
        string? entityId,
        DateTime occurredAtUtc,
        string? correlationId,
        string? changesJson,
        AuditOutcome outcome,
        AuditSource source)
    {
        ActorUserId = actorUserId;
        Action = action;
        EntityName = entityName;
        EntityId = entityId;
        OccurredAtUtc = occurredAtUtc;
        CorrelationId = correlationId;
        ChangesJson = changesJson;
        Outcome = outcome;
        Source = source;
    }

    /// <summary>The user who did it. Null for the system itself or for a failed login with an unknown user.</summary>
    public string? ActorUserId { get; private set; }

    /// <summary>What happened, for example "Employee.Transferred" or "Auth.LoginFailed".</summary>
    public string Action { get; private set; }

    /// <summary>The kind of record affected, for example "Employee".</summary>
    public string EntityName { get; private set; }

    public string? EntityId { get; private set; }

    public DateTime OccurredAtUtc { get; private set; }

    /// <summary>The id of the web request, to find the matching application logs.</summary>
    public string? CorrelationId { get; private set; }

    /// <summary>Changed fields with their old and new values, as JSON.</summary>
    public string? ChangesJson { get; private set; }

    public AuditOutcome Outcome { get; private set; }

    public AuditSource Source { get; private set; }

    public static AuditLog Record(
        string? actorUserId,
        string action,
        string entityName,
        string? entityId,
        DateTime occurredAtUtc,
        AuditOutcome outcome,
        AuditSource source,
        string? correlationId = null,
        string? changesJson = null) =>
        new(
            Guard.Optional(actorUserId, UserIdMaxLength, "Actor"),
            Guard.Required(action, ActionMaxLength, "Action"),
            Guard.Required(entityName, EntityNameMaxLength, "Entity name"),
            Guard.Optional(entityId, EntityIdMaxLength, "Entity id"),
            Guard.Utc(occurredAtUtc, "Occurred time"),
            Guard.Optional(correlationId, CorrelationIdMaxLength, "Correlation id"),
            string.IsNullOrWhiteSpace(changesJson) ? null : changesJson,
            Enum.IsDefined(outcome) ? outcome : throw new DomainException("Audit outcome is not valid."),
            Enum.IsDefined(source) ? source : throw new DomainException("Audit source is not valid."));
}
