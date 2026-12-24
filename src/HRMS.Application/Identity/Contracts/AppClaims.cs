namespace HRMS.Application.Identity.Contracts;

/// <summary>Names of the extra facts kept in the login cookie.</summary>
public static class AppClaims
{
    /// <summary>Present only while the user must choose a new password before doing anything else.</summary>
    public const string MustChangePassword = "hrms:must-change-password";

    /// <summary>The employee's name, shown in the menu. Missing when the account has no employee record.</summary>
    public const string FullName = "hrms:full-name";
}
