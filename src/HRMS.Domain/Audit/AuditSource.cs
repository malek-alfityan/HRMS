namespace HRMS.Domain.Audit;

/// <summary>Where the action came from.</summary>
public enum AuditSource
{
    Web = 1,
    Api = 2,
    System = 3,
}
