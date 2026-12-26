using HRMS.Application.Common;
using HRMS.Application.Reporting;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Reporting;

/// <summary>SQL Server does the counting; no employee is loaded.</summary>
internal sealed class Dashboard(
    HrmsDbContext db, ReportScope scope, LeaveApprovers approvers, AttendanceSummary attendance, CompanyClock clock) : IDashboard
{
    public async Task<Headcount> CountEmployeesAsync(CancellationToken cancellationToken = default)
    {
        var employees = await scope.EmployeesAsync(cancellationToken);

        var onLeave = db.EmployeesOnLeave(clock.Today);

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
            await employees.Working().CountAsync(e => onLeave.Contains(e.Id), cancellationToken),
            byDepartment);
    }

    public async Task<PendingLeave> CountPendingLeaveAsync(CancellationToken cancellationToken = default)
    {
        var employees = await scope.EmployeesAsync(cancellationToken);
        var total = await CountAsync(db.LeaveRequests.Where(r => LeaveRequestRules.PendingStatuses.Contains(r.Status)));
        var forManager = await CountAsync(await approvers.WaitingForManagersAsync(cancellationToken));
        return new PendingLeave(forManager, total - forManager);

        Task<int> CountAsync(IQueryable<LeaveRequest> requests) =>
            requests.CountAsync(r => employees.Any(e => e.Id == r.EmployeeId), cancellationToken);
    }

    public async Task<AttendanceTotals> CountAttendanceAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var employees = await scope.EmployeesAsync(cancellationToken);
        return AttendanceTotals.Sum((await attendance.CountAsync(employees, from, to, cancellationToken)).Values);
    }

    public async Task<int> CountNewHiresAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var employees = await scope.EmployeesAsync(cancellationToken);
        return await employees.HiredIn(from, to).CountAsync(cancellationToken);
    }
}
