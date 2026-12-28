using HRMS.Application.Employees;
using HRMS.Application.Identity;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Persistence.Seeding;

/// <summary>The two people who start the system. Both choose a new password at the first sign-in.</summary>
public sealed record FirstSetupInput(
    string AdminEmail,
    string AdminPassword,
    string HrFirstName,
    string HrLastName,
    string HrEmail,
    DateOnly HrHireDate,
    string HrPassword);

public enum SetupState
{
    /// <summary>The database does not exist, or is older than the program.</summary>
    NeedsMigrations,

    Ready,

    /// <summary>There are accounts already. The Admin adds the others in the system.</summary>
    AlreadyDone,
}

/// <summary>
/// Prepares an empty production database. The first HR Manager is part of it, because the Admin cannot add employees
/// and an HR account needs an employee: without this one, nobody could add the first employee.
/// </summary>
internal sealed class FirstSetup(
    HrmsDbContext db,
    BaseData baseData,
    IEmployeeService employees,
    IUserAccounts accounts,
    UserManager<ApplicationUser> userManager)
{
    public async Task<SetupState> GetStateAsync(CancellationToken cancellationToken = default)
    {
        if ((await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
        {
            return SetupState.NeedsMigrations;
        }

        return await db.Users.AnyAsync(cancellationToken) ? SetupState.AlreadyDone : SetupState.Ready;
    }

    public async Task<bool> IsPasswordAllowedAsync(string password)
    {
        foreach (var validator in userManager.PasswordValidators)
        {
            if (!(await validator.ValidateAsync(userManager, new ApplicationUser(), password)).Succeeded)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>All of it or nothing.</summary>
    public async Task RunAsync(FirstSetupInput input, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (await GetStateAsync(cancellationToken) != SetupState.Ready)
        {
            throw new InvalidOperationException("The first setup needs an up-to-date database without accounts.");
        }

        await baseData.SeedAsync(cancellationToken);
        await accounts.CreateAsync(
            new NewAccount(null, Roles.SystemAdministrator, input.AdminEmail, input.AdminPassword), cancellationToken);

        var department = Department.Create("HR", "Human Resources", "الموارد البشرية");
        db.Departments.Add(department);
        await db.SaveChangesAsync(cancellationToken); // The position needs the department's id.
        var position = Position.Create("HR-MGR", "HR Manager", "مدير الموارد البشرية", departmentId: department.Id);
        db.Positions.Add(position);
        await db.SaveChangesAsync(cancellationToken);

        var employeeId = await employees.CreateAsync(
            new EmployeeDetailsInput(
                input.HrFirstName, input.HrLastName, null, null, input.HrEmail, null, null, EmploymentType.FullTime, null),
            new EmployeeStartInput(input.HrHireDate, EmploymentStatus.Active, department.Id, position.Id, null),
            photo: null,
            cancellationToken);
        department.AssignManager(employeeId);
        await accounts.CreateAsync(
            new NewAccount(employeeId, Roles.HRManager, input.HrEmail, input.HrPassword), cancellationToken); // Saves the manager too.

        await transaction.CommitAsync(cancellationToken);
    }
}
