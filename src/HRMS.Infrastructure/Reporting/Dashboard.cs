using HRMS.Application.Reporting;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Reporting;

/// <summary>SQL Server does the counting; no employee is loaded.</summary>
internal sealed class Dashboard(HrmsDbContext db, ReportScope scope) : IDashboard
{
    public async Task<Headcount> CountEmployeesAsync(CancellationToken cancellationToken = default)
    {
        var employees = await scope.EmployeesAsync(cancellationToken);

        var byStatus = await employees
            .GroupBy(e => e.EmploymentStatus)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, cancellationToken);

        var byDepartment = await (
            from employee in employees.Working()
            join department in db.Departments on employee.DepartmentId equals department.Id
            group employee by new { department.Id, department.NameEn } into members
            orderby members.Count() descending, members.Key.NameEn, members.Key.Id
            select new DepartmentHeadcount(members.Key.NameEn, members.Count()))
            .ToListAsync(cancellationToken);

        return new Headcount(
            Enum.GetValues<EmploymentStatus>().ToDictionary(status => status, status => byStatus.GetValueOrDefault(status)),
            byDepartment);
    }

    public async Task<int> CountNewHiresAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var employees = await scope.EmployeesAsync(cancellationToken);
        return await employees.CountAsync(e => e.HireDate >= from && e.HireDate <= to, cancellationToken);
    }
}
