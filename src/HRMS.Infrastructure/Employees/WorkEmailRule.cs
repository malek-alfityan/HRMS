using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

/// <summary>
/// One work email belongs to one current employee. A deleted or former employee does not hold it any more, so someone
/// who returns to the company gets a new record with the same email. The unique index is the real guarantee.
/// </summary>
internal static class WorkEmailRule
{
    /// <summary>The same rule as the query below, for the unique index.</summary>
    public const string IndexFilter =
        $"{EntityTypeBuilderExtensions.NotDeletedFilter} AND [{nameof(Employee.EmploymentStatus)}] <> '{nameof(EmploymentStatus.Terminated)}'";

    public static Task<bool> IsUsedByAnotherAsync(HrmsDbContext db, Employee employee, CancellationToken cancellationToken) =>
        db.Employees.AnyAsync(
            e => e.WorkEmail == employee.WorkEmail
                && e.Id != employee.Id
                && e.EmploymentStatus != EmploymentStatus.Terminated,
            cancellationToken);
}
