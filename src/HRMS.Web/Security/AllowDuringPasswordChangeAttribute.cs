namespace HRMS.Web.Security;

/// <summary>Marks the few pages a user can open before choosing a new password.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowDuringPasswordChangeAttribute : Attribute;
