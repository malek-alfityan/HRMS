using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Employees;

namespace HRMS.Infrastructure.Reporting;

/// <summary>Whose data the numbers and reports of this user are about. Everything in Reporting starts from this query.</summary>
internal sealed class ReportScope(EmployeeAccess access, ICurrentUser currentUser)
{
    public async Task<IQueryable<Employee>> EmployeesAsync(CancellationToken cancellationToken = default)
    {
        var visible = await access.VisibleEmployeesAsync(cancellationToken);

        if (currentUser.HasPermission(Permissions.ViewAllEmployees))
        {
            return visible;
        }

        // Managers may open their own record, but the numbers are about their team.
        var userId = currentUser.UserId;
        return visible.Where(e => e.IdentityUserId != userId);
    }
}
