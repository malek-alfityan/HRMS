using HRMS.Application.Common;

namespace HRMS.Application.Identity;

public enum AccountStatusFilter
{
    All,
    Active,
    Disabled,
}

/// <summary>What the Admin chose above the list of accounts.</summary>
public sealed record AccountQuery
{
    /// <summary>Part of the account email, or of the employee's name or number.</summary>
    public string? Search { get; init; }

    public string? Role { get; init; }

    public AccountStatusFilter Status { get; init; }

    public int Page { get; init; } = 1;
}

/// <param name="EmployeeName">Null when the account has no employee record.</param>
/// <param name="LastSignIn">Company time; null when nobody has signed in yet.</param>
public sealed record AccountListItem(
    string Id, string Email, string? EmployeeName, string? Role, bool IsDisabled, DateTime? LastSignIn);

/// <param name="Active">Not disabled; the locked ones are part of them.</param>
/// <param name="Locked">Locked for a few minutes after wrong passwords.</param>
public sealed record AccountCounts(int Active, int Disabled, int Locked);

/// <param name="IsOwn">The account of the signed-in user, who cannot manage it here.</param>
/// <param name="IsBlockedByEmployee">
/// The account is fine, but nobody can sign in with it because of the employee record (suspended, left or deleted).
/// </param>
/// <param name="CanBeLinkedAgain">The employee has left. If they return, the account moves to their new record.</param>
public sealed record AccountDetails(
    string Id,
    string Email,
    string? EmployeeName,
    string? EmployeeNumber,
    string? Role,
    bool IsDisabled,
    bool IsOwn,
    bool IsBlockedByEmployee,
    bool CanBeLinkedAgain);

public sealed record AccountEmployeeOption(int EmployeeId, string Name, string EmployeeNumber, string WorkEmail);

/// <param name="EmployeeId">Null only for the roles in Roles.CanHaveNoEmployee.</param>
public sealed record NewAccount(int? EmployeeId, string Role, string Email, string TemporaryPassword);

/// <summary>
/// What the Admin can do with login accounts (UC-03, UC-04). The Admin sees the name and number of an employee
/// and nothing else about them. Accounts are never deleted.
/// Every method that changes an account returns false when there is no such account, refuses the user's own account,
/// and writes to the audit log. After a change of role or password, or when the account is disabled,
/// its open sessions end within a few minutes.
/// </summary>
public interface IUserAccounts
{
    const int PageSize = 10;

    /// <summary>A page number past the end gives the last page.</summary>
    Task<PagedList<AccountListItem>> ListAsync(AccountQuery query, CancellationToken cancellationToken = default);

    Task<AccountCounts> CountAsync(CancellationToken cancellationToken = default);

    Task<AccountDetails?> FindAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Current employees who have no account.</summary>
    Task<IReadOnlyList<AccountEmployeeOption>> ListEmployeeOptionsAsync(CancellationToken cancellationToken = default);

    /// <summary>The user must choose a new password at the first sign-in.</summary>
    /// <returns>The id of the account.</returns>
    Task<string> CreateAsync(NewAccount account, CancellationToken cancellationToken = default);

    Task<bool> ChangeRoleAsync(string id, string role, CancellationToken cancellationToken = default);

    /// <summary>
    /// Also ends a lock caused by wrong passwords. The user must choose a new password at the next sign-in.
    /// A disabled account stays disabled.
    /// </summary>
    Task<bool> ResetPasswordAsync(string id, string temporaryPassword, CancellationToken cancellationToken = default);

    Task<bool> DisableAsync(string id, CancellationToken cancellationToken = default);

    Task<bool> EnableAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Moves the account of someone who left and returned to their new employee record, with a new temporary password.</summary>
    Task<bool> LinkToNewRecordAsync(
        string id, int employeeId, string linkPassword, CancellationToken cancellationToken = default);
}
