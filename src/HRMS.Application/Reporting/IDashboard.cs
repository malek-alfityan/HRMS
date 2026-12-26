using HRMS.Domain.Employees;

namespace HRMS.Application.Reporting;

public sealed record DepartmentHeadcount(string Department, int Employees);

/// <summary>How many employees there are now. What each number means is in docs/decisions/0003.</summary>
/// <param name="ByStatus">Every status, also those without employees.</param>
/// <param name="ActiveByDepartment">Largest first, only departments with active employees. The numbers add up to <see cref="Active"/>.</param>
public sealed record Headcount(
    IReadOnlyDictionary<EmploymentStatus, int> ByStatus, IReadOnlyList<DepartmentHeadcount> ActiveByDepartment)
{
    /// <summary>The active employees: Active and Probation.</summary>
    public int Active => ByStatus[EmploymentStatus.Active] + ByStatus[EmploymentStatus.Probation];
}

/// <summary>
/// The numbers of the dashboard (FR-07). HR and the Auditor get the whole company; a department manager gets
/// the employees who report to them, without the manager.
/// </summary>
public interface IDashboard
{
    Task<Headcount> CountEmployeesAsync(CancellationToken cancellationToken = default);

    /// <summary>The employees with a hire date from <paramref name="from"/> to <paramref name="to"/>, both included, even if they left later.</summary>
    Task<int> CountNewHiresAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}
