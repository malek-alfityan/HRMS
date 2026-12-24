using System.Security.Claims;

using HRMS.Application.Employees.Contracts;
using HRMS.Application.Identity.Contracts;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace HRMS.Infrastructure.Identity;

/// <summary>
/// Builds the content of the login cookie. Adds MustChangePassword and the employee's name, so every page
/// can use them without reading the database (the error page must work even when the database does not).
/// </summary>
internal sealed class ApplicationUserClaimsFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> options,
    IEmployeeSummaries employeeSummaries)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        if (user.MustChangePassword)
        {
            identity.AddClaim(new Claim(AppClaims.MustChangePassword, "true"));
        }

        if (await employeeSummaries.FindByUserIdAsync(user.Id) is { } employee)
        {
            identity.AddClaim(new Claim(AppClaims.FullName, employee.FullName));
        }

        return identity;
    }
}
