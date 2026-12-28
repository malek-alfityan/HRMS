using System.Data;

using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Identity;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Audit;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.Persistence;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.UserAccounts;

/// <summary>
/// Joins accounts with employees, so it needs the database context. It is not in the Identity folder because
/// the context itself depends on that one, and the two would then depend on each other.
/// </summary>
internal sealed class UserAccounts(
    HrmsDbContext db,
    UserManager<ApplicationUser> userManager,
    IAuditLogger auditLogger,
    ICurrentUser currentUser,
    CompanyClock clock)
    : IUserAccounts
{
    public async Task<PagedList<AccountListItem>> ListAsync(AccountQuery query, CancellationToken cancellationToken = default)
    {
        var accounts = Filter(Accounts(), query);

        const int pageSize = IUserAccounts.PageSize;
        var totalCount = await accounts.CountAsync(cancellationToken);
        var page = Math.Clamp(query.Page, 1, PagedList<AccountListItem>.PageCountFor(totalCount, pageSize));

        var rows = await accounts
            .OrderBy(row => row.User.Email)
            .ThenBy(row => row.User.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new
            {
                row.User.Id,
                row.User.Email,
                EmployeeName = row.Employee == null ? null : row.Employee.FirstNameEn + " " + row.Employee.LastNameEn,
                row.Role,
                row.User.LockoutEnd,
                LastSignInUtc = db.AuditLogs
                    .Where(log => log.EntityName == UserAudit.EntityName
                        && log.EntityId == row.User.Id
                        && log.Action == UserAudit.LoginSucceeded)
                    .Max(log => (DateTime?)log.OccurredAtUtc),
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(row => new AccountListItem(
            row.Id,
            row.Email!,
            row.EmployeeName,
            row.Role,
            row.LockoutEnd >= ApplicationUser.DisabledUntil,
            row.LastSignInUtc is { } time ? clock.ToCompanyTime(time) : null));

        return new PagedList<AccountListItem>([.. items], totalCount, page, pageSize);
    }

    public async Task<AccountCounts> CountAsync(CancellationToken cancellationToken = default)
    {
        var now = new DateTimeOffset(clock.UtcNow, TimeSpan.Zero);
        var total = await db.Users.CountAsync(cancellationToken);
        var disabled = await db.Users.CountAsync(u => u.LockoutEnd >= ApplicationUser.DisabledUntil, cancellationToken);
        var locked = await db.Users.CountAsync(
            u => u.LockoutEnd > now && u.LockoutEnd < ApplicationUser.DisabledUntil, cancellationToken);

        return new AccountCounts(total - disabled, disabled, locked);
    }

    public async Task<AccountDetails?> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        var row = await Accounts().SingleOrDefaultAsync(row => row.User.Id == id, cancellationToken);
        if (row is null)
        {
            return null;
        }

        var employee = row.Employee;
        return new AccountDetails(
            row.User.Id,
            row.User.Email!,
            employee is null ? null : $"{employee.FirstNameEn} {employee.LastNameEn}",
            employee?.EmployeeNumber,
            row.Role,
            IsDisabled(row.User),
            row.User.Id == currentUser.UserId,
            employee is not null
                && (employee.IsDeleted || employee.EmploymentStatus is EmploymentStatus.Suspended or EmploymentStatus.Terminated),
            employee is { IsDeleted: false, EmploymentStatus: EmploymentStatus.Terminated });
    }

    public async Task<IReadOnlyList<AccountEmployeeOption>> ListEmployeeOptionsAsync(CancellationToken cancellationToken = default) =>
        await EmployeesWithoutAccount()
            .OrderBy(e => e.FirstNameEn)
            .ThenBy(e => e.LastNameEn)
            .ThenBy(e => e.Id)
            .Select(e => new AccountEmployeeOption(e.Id, e.FirstNameEn + " " + e.LastNameEn, e.EmployeeNumber, e.WorkEmail))
            .ToListAsync(cancellationToken);

    public async Task<string> CreateAsync(NewAccount account, CancellationToken cancellationToken = default)
    {
        EnsureRoleExists(account.Role);
        if (account.EmployeeId is null && !Roles.CanHaveNoEmployee(account.Role))
        {
            throw new DomainException(UserMessages.AccountNeedsEmployee, nameof(NewAccount.EmployeeId));
        }

        // The first setup creates its accounts inside a transaction of its own.
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var employee = account.EmployeeId is { } employeeId
            ? await LoadEmployeeWithoutAccountAsync(employeeId, cancellationToken)
            : null;

        var email = account.Email.Trim().ToLowerInvariant();
        var user = new ApplicationUser { UserName = email, Email = email, MustChangePassword = true };
        EnsureSucceeded(await userManager.CreateAsync(user, account.TemporaryPassword), nameof(NewAccount.TemporaryPassword));
        EnsureSucceeded(await userManager.AddToRoleAsync(user, account.Role));
        employee?.LinkUserAccount(user.Id);

        await RecordAsync(
            "User.Created",
            user,
            [new("Email", null, email), new("Role", null, account.Role), new("Employee", null, employee?.EmployeeNumber)],
            cancellationToken); // Saves the link too.
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return user.Id;
    }

    public Task<bool> ChangeRoleAsync(string id, string role, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            id,
            async user =>
            {
                EnsureRoleExists(role);
                var oldRoles = await userManager.GetRolesAsync(user);
                if (oldRoles is [var only] && only == role)
                {
                    return;
                }

                if (!Roles.CanHaveNoEmployee(role)
                    && !await db.Employees.IgnoreQueryFilters().AnyAsync(e => e.IdentityUserId == id, cancellationToken))
                {
                    throw new DomainException(UserMessages.AccountRoleNeedsEmployee, nameof(role));
                }

                if (oldRoles.Contains(Roles.SystemAdministrator))
                {
                    await EnsureAnotherAdministratorAsync(id, cancellationToken);
                }

                EnsureSucceeded(await userManager.RemoveFromRolesAsync(user, oldRoles));
                EnsureSucceeded(await userManager.AddToRoleAsync(user, role));
                EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user)); // Ends the open sessions.
                await RecordAsync(
                    "User.RoleChanged", user, [new("Role", string.Join(", ", oldRoles), role)], cancellationToken);
            },
            cancellationToken);

    public Task<bool> ResetPasswordAsync(string id, string temporaryPassword, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            id,
            async user =>
            {
                await SetTemporaryPasswordAsync(user, temporaryPassword, nameof(temporaryPassword));
                await RecordAsync("User.PasswordReset", user, null, cancellationToken);
            },
            cancellationToken);

    public Task<bool> DisableAsync(string id, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            id,
            async user =>
            {
                if (IsDisabled(user))
                {
                    return;
                }

                if (await userManager.IsInRoleAsync(user, Roles.SystemAdministrator))
                {
                    await EnsureAnotherAdministratorAsync(id, cancellationToken);
                }

                user.LockoutEnabled = true; // Without it Identity ignores the end date.
                user.LockoutEnd = ApplicationUser.DisabledUntil;
                EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user)); // Saves, and ends the open sessions.
                await RecordAsync("User.Disabled", user, null, cancellationToken);
            },
            cancellationToken);

    public Task<bool> EnableAsync(string id, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            id,
            async user =>
            {
                if (!IsDisabled(user))
                {
                    return;
                }

                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
                EnsureSucceeded(await userManager.UpdateAsync(user));
                await RecordAsync("User.Enabled", user, null, cancellationToken);
            },
            cancellationToken);

    public Task<bool> LinkToNewRecordAsync(
        string id, int employeeId, string linkPassword, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            id,
            async user =>
            {
                var oldRecord = await db.Employees.SingleOrDefaultAsync(
                    e => e.IdentityUserId == id && e.EmploymentStatus == EmploymentStatus.Terminated, cancellationToken)
                    ?? throw new DomainException(UserMessages.AccountLinkNotAllowed);
                var newRecord = await LoadEmployeeWithoutAccountAsync(employeeId, cancellationToken);

                // Two saves, because one account may never belong to two records, not even for a moment.
                oldRecord.UnlinkUserAccount();
                await db.SaveChangesAsync(cancellationToken);
                newRecord.LinkUserAccount(id);

                await SetTemporaryPasswordAsync(user, linkPassword, nameof(linkPassword));
                await RecordAsync(
                    "User.Linked", user, [new("Employee", oldRecord.EmployeeNumber, newRecord.EmployeeNumber)], cancellationToken);
            },
            cancellationToken);

    private IQueryable<AccountRow> Accounts() =>
        // Deleted employees too, or their account would look as if it belonged to nobody.
        from user in db.Users.AsNoTracking().IgnoreQueryFilters()
        join employee in db.Employees on user.Id equals employee.IdentityUserId into linked
        from employee in linked.DefaultIfEmpty()
        select new AccountRow
        {
            User = user,
            Employee = employee,
            Role = db.UserRoles
                .Where(userRole => userRole.UserId == user.Id)
                .Join(db.Roles, userRole => userRole.RoleId, role => role.Id, (_, role) => role.Name)
                .FirstOrDefault(),
        };

    private static IQueryable<AccountRow> Filter(IQueryable<AccountRow> accounts, AccountQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = query.Search.Trim();
            accounts = accounts.Where(row =>
                row.User.Email!.Contains(text)
                || (row.Employee != null
                    && (row.Employee.EmployeeNumber.Contains(text)
                        || (row.Employee.FirstNameEn + " " + row.Employee.LastNameEn).Contains(text))));
        }

        if (!string.IsNullOrEmpty(query.Role))
        {
            accounts = accounts.Where(row => row.Role == query.Role);
        }

        return query.Status switch
        {
            AccountStatusFilter.Active => accounts.Where(row =>
                row.User.LockoutEnd == null || row.User.LockoutEnd < ApplicationUser.DisabledUntil),
            AccountStatusFilter.Disabled => accounts.Where(row => row.User.LockoutEnd >= ApplicationUser.DisabledUntil),
            _ => accounts,
        };
    }

    private IQueryable<Employee> EmployeesWithoutAccount() =>
        db.Employees.Where(e => e.IdentityUserId == null && e.EmploymentStatus != EmploymentStatus.Terminated);

    private async Task<Employee> LoadEmployeeWithoutAccountAsync(int employeeId, CancellationToken cancellationToken) =>
        await EmployeesWithoutAccount().SingleOrDefaultAsync(e => e.Id == employeeId, cancellationToken)
            ?? throw new DomainException(UserMessages.AccountEmployeeNotAvailable, nameof(employeeId));

    /// <summary>
    /// Identity saves after every step, so the steps share a transaction. It is serializable because two Admins who
    /// disable each other at the same moment must not both succeed.
    /// </summary>
    private async Task<bool> ChangeAsync(string id, Func<ApplicationUser, Task> change, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        if (await userManager.FindByIdAsync(id) is not { } user)
        {
            return false;
        }

        if (id == currentUser.UserId)
        {
            throw new DomainException(UserMessages.OwnAccountChange);
        }

        await change(user);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task SetTemporaryPasswordAsync(ApplicationUser user, string password, string field)
    {
        user.MustChangePassword = true;
        user.AccessFailedCount = 0;
        if (!IsDisabled(user))
        {
            user.LockoutEnd = null;
        }

        // Checks the password rules, saves the user, and ends the open sessions.
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        EnsureSucceeded(await userManager.ResetPasswordAsync(user, token, password), field);
    }

    // Admins cannot change their own account, but one who was just disabled may still have an open session.
    private async Task EnsureAnotherAdministratorAsync(string exceptId, CancellationToken cancellationToken)
    {
        var hasAnother = await Accounts().AnyAsync(
            row => row.User.Id != exceptId
                && row.Role == Roles.SystemAdministrator
                && (row.User.LockoutEnd == null || row.User.LockoutEnd < ApplicationUser.DisabledUntil)
                && (row.Employee == null
                    || (!row.Employee.IsDeleted
                        && row.Employee.EmploymentStatus != EmploymentStatus.Suspended
                        && row.Employee.EmploymentStatus != EmploymentStatus.Terminated)),
            cancellationToken);

        if (!hasAnother)
        {
            throw new DomainException(UserMessages.LastAdministrator);
        }
    }

    private Task RecordAsync(
        string action, ApplicationUser user, IReadOnlyList<AuditChange>? changes, CancellationToken cancellationToken) =>
        auditLogger.RecordAsync(
            action, UserAudit.EntityName, user.Id, currentUser.UserId, AuditOutcome.Success, changes, cancellationToken);

    private static bool IsDisabled(ApplicationUser user) => user.LockoutEnd >= ApplicationUser.DisabledUntil;

    private static void EnsureRoleExists(string role)
    {
        if (!Roles.All.Contains(role))
        {
            throw new DomainException(UserMessages.AccountRoleNotAvailable, nameof(role));
        }
    }

    /// <param name="passwordField">Where to show problems with the password. Null when the step does not set one.</param>
    private static void EnsureSucceeded(IdentityResult result, string? passwordField = null)
    {
        if (result.Succeeded)
        {
            return;
        }

        var codes = result.Errors.Select(e => e.Code).ToHashSet();

        if (codes.Contains(nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            throw new DomainException(UserMessages.RecordChangedByAnotherUser);
        }

        if (codes.Contains(nameof(IdentityErrorDescriber.DuplicateEmail))
            || codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            throw new DomainException(UserMessages.AccountEmailInUse, nameof(NewAccount.Email));
        }

        if (codes.Contains(nameof(IdentityErrorDescriber.InvalidEmail))
            || codes.Contains(nameof(IdentityErrorDescriber.InvalidUserName)))
        {
            throw new DomainException(UserMessages.AccountEmailNotValid, nameof(NewAccount.Email));
        }

        if (passwordField is null)
        {
            throw new InvalidOperationException($"The account could not be saved: {string.Join(", ", codes)}.");
        }

        // Identity's own password rules, already written for users.
        throw new DomainException(string.Join(" ", result.Errors.Select(e => e.Description)), passwordField);
    }

    private sealed class AccountRow
    {
        public required ApplicationUser User { get; init; }

        public required Employee? Employee { get; init; }

        public required string? Role { get; init; }
    }
}
