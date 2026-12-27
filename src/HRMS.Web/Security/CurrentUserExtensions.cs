using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;

namespace HRMS.Web.Security;

internal static class CurrentUserExtensions
{
    /// <summary>An employee who may see only themselves has My profile instead of a list. The same for the page and the API.</summary>
    public static bool CanListEmployees(this ICurrentUser user) =>
        user.HasPermission(Permissions.ViewAllEmployees) || user.HasPermission(Permissions.ViewDirectReports);
}
