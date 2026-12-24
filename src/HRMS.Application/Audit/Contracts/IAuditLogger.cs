using HRMS.Domain.Audit;

namespace HRMS.Application.Audit.Contracts;

/// <param name="Field">For example "Role".</param>
public sealed record AuditChange(string Field, string? Old, string? New);

/// <summary>
/// Records an event that is not a change to a business record, such as a sign-in.
/// Changes to business records are recorded automatically when they are saved; do not call this for them.
/// </summary>
public interface IAuditLogger
{
    /// <param name="action">For example "Auth.LoginFailed".</param>
    /// <param name="entityName">The kind of record the event is about, for example "User".</param>
    /// <param name="entityId">Null when the record is unknown, for example a login with an email that does not exist.</param>
    /// <param name="actorUserId">Who did it, or null when that is not known for sure.</param>
    /// <param name="changes">What changed, if anything. Never put a password here.</param>
    Task RecordAsync(
        string action,
        string entityName,
        string? entityId,
        string? actorUserId,
        AuditOutcome outcome,
        IReadOnlyList<AuditChange>? changes = null,
        CancellationToken cancellationToken = default);
}
