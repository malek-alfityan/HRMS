using System.Security.Claims;

using HRMS.Application.Identity.Contracts;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace HRMS.Infrastructure.Identity;

/// <summary>
/// Builds the content of the login cookie. Adds MustChangePassword, so every request can check it
/// without reading the database.
/// </summary>
internal sealed class ApplicationUserClaimsFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        if (user.MustChangePassword)
        {
            identity.AddClaim(new Claim(AppClaims.MustChangePassword, "true"));
        }

        return identity;
    }
}
