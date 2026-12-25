using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

/// <param name="WindowHours">Setting Hrms:EmployeeDeleteWindowHours.</param>
internal sealed record EmployeeDeletionSettings(int WindowHours);

internal sealed class EmployeeDeletion(
    HrmsDbContext db,
    EmployeeDeletionSettings settings,
    CompanyClock clock,
    TimeProvider timeProvider,
    ICurrentUser currentUser)
    : IEmployeeDeletion
{
    public async Task<DeletionCandidate?> FindCandidateAsync(int employeeId, CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees
            .Where(e => e.Id == employeeId)
            .Select(e => new
            {
                e.EmployeeNumber,
                Name = e.FirstNameEn + " " + e.LastNameEn,
                e.CreatedAtUtc,
                RowVersion = EF.Property<byte[]>(e, EntityTypeBuilderExtensions.RowVersion),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return employee is null
            ? null
            : new DeletionCandidate(
                employee.EmployeeNumber, employee.Name, IsInTime(employee.CreatedAtUtc), settings.WindowHours, employee.RowVersion);
    }

    public async Task<bool> DeleteAsync(int employeeId, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees.SingleOrDefaultAsync(e => e.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return false;
        }

        UseVersion(employee, rowVersion);
        await EnsureCanBeDeletedAsync(employee, cancellationToken);

        db.Employees.Remove(employee); // The interceptor turns it into a soft delete.
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<DeletedEmployee>> ListDeletedAsync(CancellationToken cancellationToken = default)
    {
        var rows = await (
            from employee in db.Employees.IgnoreQueryFilters()
            join department in db.Departments on employee.DepartmentId equals department.Id
            where employee.IsDeleted
            orderby employee.DeletedAtUtc descending
            select new
            {
                employee.Id,
                employee.EmployeeNumber,
                Name = employee.FirstNameEn + " " + employee.LastNameEn,
                Department = department.NameEn,
                employee.DeletedAtUtc,
                DeletedBy = db.Employees
                        .Where(e => e.IdentityUserId == employee.DeletedByUserId)
                        .Select(e => e.FirstNameEn + " " + e.LastNameEn)
                        .FirstOrDefault()
                    ?? db.Users.Where(u => u.Id == employee.DeletedByUserId).Select(u => u.Email).FirstOrDefault(),
                RowVersion = EF.Property<byte[]>(employee, EntityTypeBuilderExtensions.RowVersion),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(row => new DeletedEmployee(
                row.Id, row.EmployeeNumber, row.Name, row.Department,
                clock.ToCompanyTime(row.DeletedAtUtc!.Value), row.DeletedBy, row.RowVersion)),
        ];
    }

    public async Task<RestoreResult> RestoreAsync(
        int employeeId, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees
            .IgnoreQueryFilters()
            .Include(e => e.History)
            .SingleOrDefaultAsync(e => e.Id == employeeId && e.IsDeleted, cancellationToken);
        if (employee is null)
        {
            return RestoreResult.NotFound;
        }

        UseVersion(employee, rowVersion);
        var isFormer = employee.EmploymentStatus == EmploymentStatus.Terminated;

        if (!isFormer && await WorkEmailRule.IsUsedByAnotherAsync(db, employee, cancellationToken))
        {
            throw new DomainException(UserMessages.RestoreEmailInUse);
        }

        employee.Restore();

        // While the record was deleted, the manager may have moved, left, or been deleted too.
        var losesManager = !isFormer
            && employee.ManagerEmployeeId is not null
            && !await db.Employees.AnyAsync(
                e => e.Id == employee.ManagerEmployeeId
                    && e.DepartmentId == employee.DepartmentId
                    && e.EmploymentStatus != EmploymentStatus.Terminated,
                cancellationToken);

        if (losesManager)
        {
            var startedOn = employee.History.Single(h => h.IsCurrent).StartDate;
            var changeDate = clock.Today > startedOn ? clock.Today : startedOn.AddDays(1);
            employee.ChangeAssignment(
                employee.DepartmentId, employee.PositionId, null, changeDate, EmploymentChangeReason.ManagerChange);
        }

        await db.SaveChangesAsync(cancellationToken);
        return losesManager ? RestoreResult.RestoredWithoutManager : RestoreResult.Restored;
    }

    private async Task EnsureCanBeDeletedAsync(Employee employee, CancellationToken cancellationToken)
    {
        if (!IsInTime(employee.CreatedAtUtc))
        {
            throw new DomainException(UserMessages.DeleteTimePassed);
        }

        if (employee.IdentityUserId is not null && employee.IdentityUserId == currentUser.UserId)
        {
            throw new DomainException(UserMessages.OwnRecordDelete);
        }

        if (await db.Departments.AnyAsync(d => d.ManagerEmployeeId == employee.Id, cancellationToken))
        {
            throw new DomainException(UserMessages.DepartmentManagerDelete);
        }

        if (await db.Employees.AnyAsync(
                e => e.ManagerEmployeeId == employee.Id && e.EmploymentStatus != EmploymentStatus.Terminated, cancellationToken))
        {
            throw new DomainException(UserMessages.ManagerWithReportsDelete);
        }

        if (await db.AttendanceSessions.AnyAsync(s => s.EmployeeId == employee.Id, cancellationToken)
            || await db.LeaveRequests.AnyAsync(r => r.EmployeeId == employee.Id, cancellationToken)
            || await db.LeaveApprovals.AnyAsync(a => a.ApproverEmployeeId == employee.Id, cancellationToken)
            || await db.LeaveBalances.AnyAsync(b => b.EmployeeId == employee.Id, cancellationToken))
        {
            throw new DomainException(UserMessages.EmployeeWithRecordsDelete);
        }
    }

    private bool IsInTime(DateTime createdAtUtc) =>
        timeProvider.GetUtcNow().UtcDateTime - createdAtUtc <= TimeSpan.FromHours(settings.WindowHours);

    // Compare with the version the user opened, not with the one read just now.
    private void UseVersion(Employee employee, byte[] rowVersion) =>
        db.Entry(employee).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;
}
