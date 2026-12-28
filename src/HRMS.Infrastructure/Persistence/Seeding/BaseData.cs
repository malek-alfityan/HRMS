using HRMS.Application.Identity.Contracts;
using HRMS.Domain.LeaveManagement;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Persistence.Seeding;

/// <summary>
/// What every database needs before the system can work, on a developer machine and on a server: the roles and the
/// leave types. Each part checks first, so running it again adds nothing. The work settings come from the migrations.
/// </summary>
internal sealed class BaseData(HrmsDbContext db, RoleManager<IdentityRole> roleManager)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync();
        await SeedLeaveTypesAsync(cancellationToken);
    }

    private async Task SeedRolesAsync()
    {
        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(role));
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Adding the role {role} failed: {string.Join(" ", result.Errors.Select(e => e.Description))}");
                }
            }
        }
    }

    private async Task SeedLeaveTypesAsync(CancellationToken cancellationToken)
    {
        if (await db.LeaveTypes.IgnoreQueryFilters().AnyAsync(cancellationToken))
        {
            return;
        }

        db.LeaveTypes.AddRange(
            LeaveType.Create("Annual", "سنوية", isPaid: true, usesBalance: true, defaultDaysPerYear: 14, countsTowardDepartmentLimit: true,
                daysAfterLongService: 21, isProrated: true, carriesOver: true),
            LeaveType.Create("Sick", "مرضية", isPaid: true, usesBalance: true, defaultDaysPerYear: 14, countsTowardDepartmentLimit: false, maxPastDays: 7),
            LeaveType.Create("Unpaid", "بدون راتب", isPaid: false, usesBalance: false, defaultDaysPerYear: 0, countsTowardDepartmentLimit: true),
            LeaveType.Create("Emergency", "طارئة", isPaid: true, usesBalance: true, defaultDaysPerYear: 3, countsTowardDepartmentLimit: false));
        await db.SaveChangesAsync(cancellationToken);
    }
}
