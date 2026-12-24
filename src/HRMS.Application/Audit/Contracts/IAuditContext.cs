using HRMS.Domain.Audit;

namespace HRMS.Application.Audit.Contracts;

/// <summary>
/// Where the current action comes from. Kept as an interface so the audit trail knows nothing about HTTP;
/// the Web project implements it.
/// </summary>
public interface IAuditContext
{
    AuditSource Source { get; }

    /// <summary>
    /// The id of the web request, or null outside a request. The error page shows the same value as the
    /// reference number, so an audit entry, a log line and a user's report can be matched.
    /// </summary>
    string? CorrelationId { get; }
}
