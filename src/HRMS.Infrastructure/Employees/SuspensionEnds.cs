using HRMS.Application.Common;
using HRMS.Application.Employees.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRMS.Infrastructure.Employees;

/// <summary>Suspensions whose planned last day has passed.</summary>
internal sealed class SuspensionEnds(IServiceScopeFactory scopes, HrmsDbContext db, CompanyClock clock)
{
    /// <returns>How many employees came back.</returns>
    public async Task<int> ReturnAllAsync(CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var ids = await db.Employees
            .Where(e => e.EmploymentStatus == EmploymentStatus.Suspended
                && e.Suspensions.Any(s => s.EndedOn == null && s.PlannedLastDay < today))
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);
        var count = 0;

        foreach (var id in ids)
        {
            // One scope for each employee: the handlers remember things about the change they handle.
            await using var scope = scopes.CreateAsyncScope();

            if (await ReturnAsync(scope.ServiceProvider, id, cancellationToken))
            {
                count++;
            }
        }

        return count;
    }

    private static async Task<bool> ReturnAsync(IServiceProvider services, int employeeId, CancellationToken cancellationToken)
    {
        var employee = await services.GetRequiredService<HrmsDbContext>().Employees
            .Include(e => e.Suspensions)
            .SingleOrDefaultAsync(e => e.Id == employeeId && e.EmploymentStatus == EmploymentStatus.Suspended, cancellationToken);

        if (employee is null)
        {
            return false;
        }

        employee.ReturnFromSuspension();

        try
        {
            await services.GetRequiredService<EmployeeChangeSaver>().SaveAsync(
                new EmployeeChange(employeeId, EmployeeChangeKind.Activated), cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false; // HR changed the employee at the same moment. The next search looks again.
        }
    }
}
