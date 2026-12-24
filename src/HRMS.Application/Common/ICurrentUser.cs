namespace HRMS.Application.Common;

/// <summary>
/// The signed-in user of the current request. Defined here so Application and Infrastructure can ask
/// "who is doing this?" without knowing anything about HTTP; the Web project implements it.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The Identity user id, or null when nobody is signed in (for example during seeding).</summary>
    string? UserId { get; }

    /// <summary>Whether the user's role has this permission (see Permissions). False when nobody is signed in.</summary>
    bool HasPermission(string permission);
}
