using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Attendance;

/// <summary>Who may correct whose attendance. The rule is here once, for the pages and for saving.</summary>
internal sealed class CorrectionScope(HrmsDbContext db, EmployeeAccess access, IUserDirectory users, ICurrentUser currentUser)
{
    /// <summary>The employees whose attendance this user may correct, including those who have left.</summary>
    public async Task<IQueryable<Employee>> EmployeesAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        var isHr = currentUser.HasPermission(Permissions.CorrectAttendance);
        var others = (await access.VisibleEmployeesAsync(cancellationToken)).Where(e => e.IdentityUserId != userId);

        if (!isHr && !currentUser.HasPermission(Permissions.ViewDirectReports))
        {
            return others.Where(e => false);
        }

        // An HR user is corrected by the direct manager. If no manager can do it, another HR user does,
        // so there is always someone who can fix a mistake.
        var hrUsers = await users.ListUserIdsWithAsync(Permissions.CorrectAttendance, cancellationToken);
        var managers = hrUsers.Union(await users.ListUserIdsWithAsync(Permissions.ViewDirectReports, cancellationToken)).ToList();
        var managersOfHr = db.Employees.Where(m => m.IdentityUserId != null && managers.Contains(m.IdentityUserId));

        return others.Where(e =>
            e.IdentityUserId != null && hrUsers.Contains(e.IdentityUserId) && managersOfHr.Any(m => m.Id == e.ManagerEmployeeId)
                ? managersOfHr.Any(m => m.Id == e.ManagerEmployeeId && m.IdentityUserId == userId)
                : isHr);
    }

    public async Task<bool> IncludesAsync(int employeeId, CancellationToken cancellationToken) =>
        await (await EmployeesAsync(cancellationToken)).AnyAsync(e => e.Id == employeeId, cancellationToken);
}
