using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Identity;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace HRMS.Infrastructure.Persistence.Seeding;

/// <summary>
/// Fills an empty development database with sample data so the app can be tried right away.
/// Runs only in the Development environment. Every part checks first, so running it again adds nothing.
/// The test accounts' password comes from user-secrets ("Seed:DevPassword"), never from code.
/// </summary>
internal sealed class DevelopmentDataSeeder(
    HrmsDbContext db,
    BaseData baseData,
    UserManager<ApplicationUser> userManager,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<DevelopmentDataSeeder> logger)
{
    public const string PasswordKey = "Seed:DevPassword";

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await baseData.SeedAsync(cancellationToken);
        await SeedOrganizationAsync(cancellationToken);
        await SeedEmployeesAndAccountsAsync(cancellationToken);
    }

    private async Task SeedOrganizationAsync(CancellationToken cancellationToken)
    {
        if (await db.Departments.IgnoreQueryFilters().AnyAsync(cancellationToken))
        {
            return;
        }

        var hr = Department.Create("HR", "Human Resources", "الموارد البشرية");
        var it = Department.Create("IT", "Information Technology", "تقنية المعلومات");
        var finance = Department.Create("FIN", "Finance", "المالية");
        db.Departments.AddRange(hr, it, finance);
        await db.SaveChangesAsync(cancellationToken); // The positions need the departments' ids.

        db.Positions.AddRange(
            Position.Create("HR-MGR", "HR Manager", "مدير الموارد البشرية", grade: "M1", departmentId: hr.Id),
            Position.Create("HR-OFF", "HR Officer", "موظف موارد بشرية", grade: "S2", departmentId: hr.Id),
            Position.Create("IT-MGR", "IT Manager", "مدير تقنية المعلومات", grade: "M1", departmentId: it.Id),
            Position.Create("IT-DEV", "Software Developer", "مطور برمجيات", grade: "S2", departmentId: it.Id),
            Position.Create("FIN-ACC", "Accountant", "محاسب", grade: "S2", departmentId: finance.Id));
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedEmployeesAndAccountsAsync(CancellationToken cancellationToken)
    {
        var password = configuration[PasswordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning(
                "Test accounts were not created: set a password with: dotnet user-secrets set \"{Key}\" \"<password>\" --project src/HRMS.Web",
                PasswordKey);
            return;
        }

        if (await db.Employees.IgnoreQueryFilters().AnyAsync(cancellationToken))
        {
            return;
        }

        var departments = await db.Departments.ToDictionaryAsync(d => d.Code, cancellationToken);
        var positions = await db.Positions.ToDictionaryAsync(p => p.Code, cancellationToken);
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        // Accounts with no employee record: the Admin and the Auditor only use the system.
        await CreateAccountAsync("admin@hrms.local", Roles.SystemAdministrator, password);
        await CreateAccountAsync("auditor@hrms.local", Roles.Auditor, password);

        // Employees first (managers before the people who report to them), then their accounts.
        var hrManager = await AddEmployeeAsync("EMP-0001", "Rana", "Haddad", "hr.manager@hrms.local",
            departments["HR"].Id, positions["HR-MGR"].Id, managerId: null, today.AddYears(-5), cancellationToken);
        var hrOfficer = await AddEmployeeAsync("EMP-0002", "Omar", "Khalil", "hr.officer@hrms.local",
            departments["HR"].Id, positions["HR-OFF"].Id, hrManager.Id, today.AddYears(-2), cancellationToken);
        var itManager = await AddEmployeeAsync("EMP-0003", "Lina", "Saleh", "it.manager@hrms.local",
            departments["IT"].Id, positions["IT-MGR"].Id, managerId: null, today.AddYears(-4), cancellationToken);
        var developer = await AddEmployeeAsync("EMP-0004", "Sami", "Nasser", "employee@hrms.local",
            departments["IT"].Id, positions["IT-DEV"].Id, itManager.Id, today.AddMonths(-8), cancellationToken);

        departments["HR"].AssignManager(hrManager.Id);
        departments["IT"].AssignManager(itManager.Id);

        hrManager.LinkUserAccount(await CreateAccountAsync(hrManager.WorkEmail, Roles.HRManager, password));
        hrOfficer.LinkUserAccount(await CreateAccountAsync(hrOfficer.WorkEmail, Roles.HROfficer, password));
        itManager.LinkUserAccount(await CreateAccountAsync(itManager.WorkEmail, Roles.DepartmentManager, password));
        developer.LinkUserAccount(await CreateAccountAsync(developer.WorkEmail, Roles.Employee, password));
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Development sample data created: 4 employees and 6 test accounts.");
    }

    private async Task<Employee> AddEmployeeAsync(
        string number, string firstName, string lastName, string email,
        int departmentId, int positionId, int? managerId, DateOnly hireDate,
        CancellationToken cancellationToken)
    {
        var employee = Employee.Create(number, firstName, lastName, email, hireDate,
            EmploymentStatus.Active, EmploymentType.FullTime, departmentId, positionId, managerId);
        db.Employees.Add(employee);
        await db.SaveChangesAsync(cancellationToken); // The next employee may need this id as its manager.
        return employee;
    }

    /// <returns>The new account's id.</returns>
    private async Task<string> CreateAccountAsync(string email, string role, string password)
    {
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            return existing.Id;
        }

        // Test accounts skip the first-login password change so they can be used right away.
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, MustChangePassword = false };
        ThrowIfFailed(await userManager.CreateAsync(user, password), $"account {email}");
        ThrowIfFailed(await userManager.AddToRoleAsync(user, role), $"role of {email}");
        return user.Id;
    }

    private static void ThrowIfFailed(IdentityResult result, string what)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join(" ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Seeding {what} failed: {errors}");
        }
    }
}
