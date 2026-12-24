namespace HRMS.Application.Identity;

/// <summary>
/// What a user can do with their own account (UC-01, UC-02). Infrastructure implements it with
/// ASP.NET Core Identity, so controllers never touch Identity or password handling directly.
/// </summary>
public interface IAccountService
{
    /// <returns>
    /// False when the sign-in failed. The reason (unknown email, wrong password, locked account, suspended employee) is written to the
    /// audit log but not returned, because telling it to the visitor would reveal which emails have an account.
    /// </returns>
    Task<bool> SignInAsync(string email, string password);

    Task SignOutAsync();

    /// <returns>The problems to show to the user; empty when the password was changed.</returns>
    Task<IReadOnlyList<string>> ChangePasswordAsync(string currentPassword, string newPassword);
}
