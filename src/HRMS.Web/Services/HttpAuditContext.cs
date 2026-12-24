using HRMS.Application.Audit.Contracts;
using HRMS.Domain.Audit;

namespace HRMS.Web.Services;

/// <summary>Describes the current HTTP request to the audit trail. No request means the system itself is acting.</summary>
internal sealed class HttpAuditContext(IHttpContextAccessor httpContextAccessor) : IAuditContext
{
    public AuditSource Source => httpContextAccessor.HttpContext switch
    {
        null => AuditSource.System,
        var context when context.Request.Path.StartsWithSegments("/api") => AuditSource.Api,
        _ => AuditSource.Web,
    };

    public string? CorrelationId => httpContextAccessor.HttpContext?.TraceIdentifier;
}
