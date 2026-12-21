using Microsoft.AspNetCore.Identity;

namespace HRMS.Infrastructure.Identity;

/// <summary>
/// A login account (ASP.NET Core Identity). It lives in Infrastructure because Identity is a framework detail;
/// the Domain only knows the account by its id (Employee.IdentityUserId).
/// A disabled account is locked out, never deleted.
/// </summary>
public sealed class ApplicationUser : IdentityUser
{
    /// <summary>True for a new account or after an Admin reset: the user must pick a new password at first login (UC-04).</summary>
    public bool MustChangePassword { get; set; }
}
