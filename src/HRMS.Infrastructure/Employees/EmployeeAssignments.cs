using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Employees.Contracts;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeAssignments(
    HrmsDbContext db,
    AssignmentRules rules,
    DepartmentHandover handover,
    EmployeeChangeSaver saver,
    CompanyClock clock,
    ICurrentUser currentUser)
    : IEmployeeAssignments
{
    public Task<CurrentAssignment?> FindCurrentAsync(int employeeId, CancellationToken cancellationToken = default) =>
        (from employee in db.Employees
         join department in db.Departments on employee.DepartmentId equals department.Id
         join position in db.Positions on employee.PositionId equals position.Id
         where employee.Id == employeeId && employee.EmploymentStatus != EmploymentStatus.Terminated
         select new CurrentAssignment(
             employee.EmployeeNumber,
             employee.FirstNameEn + " " + employee.LastNameEn,
             department.Id,
             department.NameEn,
             position.Id,
             position.TitleEn,
             employee.ManagerEmployeeId,
             db.Employees
                 .Where(manager => manager.Id == employee.ManagerEmployeeId)
                 .Select(manager => manager.FirstNameEn + " " + manager.LastNameEn)
                 .SingleOrDefault(),
             db.EmploymentHistory.Where(h => h.EmployeeId == employeeId && h.EndDate == null).Select(h => h.StartDate).Single(),
             db.Employees.Count(e => e.ManagerEmployeeId == employeeId && e.EmploymentStatus != EmploymentStatus.Terminated),
             department.ManagerEmployeeId == employeeId,
             employee.EmploymentStatus,
             employee.ContractEndDate,
             EF.Property<byte[]>(employee, EntityTypeBuilderExtensions.RowVersion)))
        .SingleOrDefaultAsync(cancellationToken);

    public Task<IReadOnlyList<ReportsManagerOption>> ListReportsManagerOptionsAsync(
        int employeeId, CancellationToken cancellationToken = default) =>
        handover.ListOptionsAsync(employeeId, cancellationToken);

    public async Task<bool> ChangeAsync(
        int employeeId, AssignmentChange change, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees
            .Include(e => e.History)
            .SingleOrDefaultAsync(e => e.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return false;
        }

        // Compare with the version the user opened, not with the one read just now.
        db.Entry(employee).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;

        currentUser.EnsureNotOwnRecord(employee, UserMessages.OwnAssignmentChange);

        if (change.EffectiveDate > clock.Today)
        {
            throw new DomainException(UserMessages.EffectiveDateInFuture, nameof(change.EffectiveDate));
        }

        await EnsureNewAssignmentFitsAsync(employee, change, cancellationToken);

        var oldDepartmentId = employee.DepartmentId;
        employee.ChangeAssignment(
            change.DepartmentId, change.PositionId, change.ManagerEmployeeId, change.EffectiveDate, change.Reason);

        if (change.DepartmentId != oldDepartmentId)
        {
            await handover.PrepareAsync(
                employeeId, oldDepartmentId, change.EffectiveDate, change.ReportsManagerEmployeeId, cancellationToken);
        }

        await saver.SaveAsync(new EmployeeChange(employeeId, EmployeeChangeKind.Moved), cancellationToken);
        return true;
    }

    private async Task EnsureNewAssignmentFitsAsync(
        Employee employee, AssignmentChange change, CancellationToken cancellationToken)
    {
        var isNewDepartment = change.DepartmentId != employee.DepartmentId;

        if (isNewDepartment)
        {
            await rules.EnsureDepartmentIsActiveAsync(change.DepartmentId, cancellationToken);
        }

        // Someone who keeps an inactive position can still get another manager.
        if (isNewDepartment || change.PositionId != employee.PositionId)
        {
            await rules.EnsurePositionFitsAsync(change.PositionId, change.DepartmentId, cancellationToken);
        }

        if (change.ManagerEmployeeId is not { } managerId)
        {
            return;
        }

        await rules.EnsureManagerFitsAsync(managerId, change.DepartmentId, cancellationToken);

        if (managerId == employee.Id
            || await handover.IsUnderAsync(managerId, employee.Id, change.DepartmentId, cancellationToken))
        {
            throw new DomainException(UserMessages.ManagerReportsToEmployee, nameof(change.ManagerEmployeeId));
        }
    }
}
