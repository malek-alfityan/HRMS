using Microsoft.AspNetCore.Identity;

namespace HRMS.Infrastructure.Identity;

/// <summary>
/// A login account (ASP.NET Core Identity). It lives in Infrastructure because Identity is a framework detail;
/// the Domain only knows the account by its id (Employee.IdentityUserId).
/// A disabled account is locked out, never deleted.
/// </summary>
public sealed class ApplicationUser : IdentityUser
{
    /// <summary>The lockout end of a disabled account. Too many wrong passwords lock an account for minutes only.</summary>
    public static readonly DateTimeOffset DisabledUntil = new(9999, 12, 31, 0, 0, 0, TimeSpan.Zero);

    /// <summary>True for a new account or after an Admin reset: the user must pick a new password at first login (UC-04).</summary>
    public bool MustChangePassword { get; set; }
}
