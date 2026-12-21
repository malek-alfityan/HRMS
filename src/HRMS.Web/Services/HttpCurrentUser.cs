using System.Security.Claims;

using HRMS.Application.Common;

namespace HRMS.Web.Services;

/// <summary>Reads the signed-in user's id from the current HTTP request.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public string? UserId => httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
}
