using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Identity;
using HRMS.Domain.Audit;

using Microsoft.AspNetCore.Identity;

namespace HRMS.Infrastructure.Identity;

internal sealed class AccountService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ICurrentUser currentUser,
    IAuditLogger auditLogger)
    : IAccountService
{
    public async Task<bool> SignInAsync(string email, string password)
    {
        var user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            SpendTimeOf(password);

            // The typed text is not stored: people sometimes type their password in the email box.
            await auditLogger.RecordAsync("Auth.LoginFailed", UserAudit.EntityName, null, null, AuditOutcome.Failure);
            return false;
        }

        // isPersistent: false, so closing the browser ends the session on a shared computer.
        var result = await signInManager.PasswordSignInAsync(user, password, isPersistent: false, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            await auditLogger.RecordAsync(UserAudit.LoginSucceeded, UserAudit.EntityName, user.Id, user.Id, AuditOutcome.Success);
            return true;
        }

        if (result.IsLockedOut || result.IsNotAllowed)
        {
            SpendTimeOf(password);
        }

        // The actor stays empty: a failed login does not prove who was typing.
        var action = result.IsLockedOut || result.IsNotAllowed ? "Auth.LoginBlocked" : "Auth.LoginFailed";
        await auditLogger.RecordAsync(action, UserAudit.EntityName, user.Id, null, AuditOutcome.Failure);
        return false;
    }

    public async Task SignOutAsync()
    {
        var userId = currentUser.UserId;
        await signInManager.SignOutAsync();
        await auditLogger.RecordAsync("Auth.LoggedOut", UserAudit.EntityName, userId, userId, AuditOutcome.Success);
    }

    public async Task<IReadOnlyList<string>> ChangePasswordAsync(string currentPassword, string newPassword)
    {
        var user = await userManager.FindByIdAsync(currentUser.UserId ?? string.Empty)
            ?? throw new InvalidOperationException("The signed-in user has no account.");

        // Otherwise a forced change could be "done" by typing the temporary password again.
        if (currentPassword == newPassword)
        {
            return [UserMessages.NewPasswordSameAsCurrent];
        }

        var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);

        if (!result.Succeeded)
        {
            await auditLogger.RecordAsync("Auth.PasswordChangeFailed", UserAudit.EntityName, user.Id, user.Id, AuditOutcome.Failure);
            return [.. result.Errors.Select(MessageFor)];
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            var update = await userManager.UpdateAsync(user);

            if (!update.Succeeded)
            {
                throw new InvalidOperationException("The password was changed, but the account could not be updated.");
            }
        }

        await auditLogger.RecordAsync("Auth.PasswordChanged", UserAudit.EntityName, user.Id, user.Id, AuditOutcome.Success);

        // Changing the password signs out this user's other devices; a new cookie keeps this one signed in.
        await signInManager.RefreshSignInAsync(user);
        return [];
    }

    // Checking a password is slow on purpose. Without the same work here, a faster answer would tell a visitor
    // that the email has no account, or that the account is closed.
    private void SpendTimeOf(string password) => userManager.PasswordHasher.HashPassword(new ApplicationUser(), password);

    private static string MessageFor(IdentityError error) =>
        error.Code == nameof(IdentityErrorDescriber.PasswordMismatch)
            ? UserMessages.CurrentPasswordIncorrect
            : error.Description; // Identity's own password rules, already written for users.
}
