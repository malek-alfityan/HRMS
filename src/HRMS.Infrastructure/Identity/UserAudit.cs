namespace HRMS.Infrastructure.Identity;

/// <summary>Names in the audit log that are both written and searched for.</summary>
internal static class UserAudit
{
    public const string EntityName = "User";
    public const string LoginSucceeded = "Auth.LoginSucceeded";
}
