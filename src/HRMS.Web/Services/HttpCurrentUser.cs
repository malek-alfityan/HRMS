using System.Security.Claims;

using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;

namespace HRMS.Web.Services;

/// <summary>Reads the signed-in user from the current HTTP request.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public string? UserId => httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

    public bool HasPermission(string permission) =>
        httpContextAccessor.HttpContext?.User is { } user && Permissions.RolesWith(permission).Any(user.IsInRole);
}
