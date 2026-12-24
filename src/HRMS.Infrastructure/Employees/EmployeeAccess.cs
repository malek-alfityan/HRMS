using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeAccess(HrmsDbContext db, ICurrentUser currentUser) : IEmployeeAccess
{
    public async Task<bool> CanViewAsync(int employeeId, CancellationToken cancellationToken = default)
    {
        var visible = await VisibleEmployeesAsync(cancellationToken);
        return await visible.AnyAsync(e => e.Id == employeeId, cancellationToken);
    }

    /// <summary>
    /// The employees this user may see. Lists, searches and single records all start from this query,
    /// so the rule exists once and SQL Server never returns a row the user should not see.
    /// </summary>
    public async Task<IQueryable<Employee>> VisibleEmployeesAsync(CancellationToken cancellationToken = default)
    {
        var employees = db.Employees.AsNoTracking();

        if (!currentUser.HasPermission(Permissions.ViewEmployees))
        {
            return employees.Where(e => false);
        }

        if (currentUser.HasPermission(Permissions.ViewAllEmployees))
        {
            return employees;
        }

        var ownId = await FindOwnEmployeeIdAsync(cancellationToken);

        if (ownId is null)
        {
            // An account without an employee record. Stop here: comparing with null below would match
            // every employee who has no manager.
            return employees.Where(e => false);
        }

        return currentUser.HasPermission(Permissions.ViewDirectReports)
            ? employees.Where(e => e.Id == ownId || e.ManagerEmployeeId == ownId)
            : employees.Where(e => e.Id == ownId);
    }

    private async Task<int?> FindOwnEmployeeIdAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;

        return userId is null
            ? null
            : await db.Employees
                .Where(e => e.IdentityUserId == userId)
                .Select(e => (int?)e.Id)
                .SingleOrDefaultAsync(cancellationToken);
    }
}
