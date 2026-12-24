using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeStatusChanges(
    HrmsDbContext db, DepartmentHandover handover, CompanyClock clock, ICurrentUser currentUser) : IEmployeeStatusChanges
{
    public Task<bool> ActivateAsync(int employeeId, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        ChangeAsync(employeeId, rowVersion, employee => employee.Activate(), cancellationToken);

    public Task<bool> SuspendAsync(
        int employeeId, string reason, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            employee =>
            {
                EnsureNotOwnRecord(employee);
                employee.Suspend(reason);
            },
            cancellationToken);

    public Task<bool> EndServiceAsync(
        int employeeId, ServiceEnd end, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            async employee =>
            {
                EnsureNotOwnRecord(employee);

                if (end.LastWorkingDay > clock.Today)
                {
                    throw new DomainException(UserMessages.LastWorkingDayInFuture, nameof(end.LastWorkingDay));
                }

                if (end.Reason != TerminationReason.Retirement && string.IsNullOrWhiteSpace(end.Note))
                {
                    throw new DomainException(UserMessages.TerminationNoteRequired, nameof(end.Note));
                }

                employee.Terminate(end.LastWorkingDay, end.Reason, end.Note);
                await handover.PrepareAsync(
                    employeeId, employee.DepartmentId, end.LastWorkingDay, end.ReportsManagerEmployeeId, cancellationToken);
            },
            cancellationToken);

    public Task<bool> RenewContractAsync(
        int employeeId, DateOnly newContractEndDate, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            employee =>
            {
                // A renewal only moves forward, so a mistyped year could never be corrected.
                if (newContractEndDate > clock.Today.AddYears(EmployeeService.MaxContractYears))
                {
                    throw new DomainException(UserMessages.ContractEndDateTooFar, nameof(newContractEndDate));
                }

                employee.RenewContract(newContractEndDate);
            },
            cancellationToken);

    private Task<bool> ChangeAsync(
        int employeeId, byte[] rowVersion, Action<Employee> change, CancellationToken cancellationToken) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            employee =>
            {
                change(employee);
                return Task.CompletedTask;
            },
            cancellationToken);

    private async Task<bool> ChangeAsync(
        int employeeId, byte[] rowVersion, Func<Employee, Task> change, CancellationToken cancellationToken)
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

        await change(employee);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    // It would sign the user out of the system in the middle of their work, and nobody should decide on themselves.
    private void EnsureNotOwnRecord(Employee employee)
    {
        if (employee.IdentityUserId is not null && employee.IdentityUserId == currentUser.UserId)
        {
            throw new DomainException(UserMessages.OwnStatusChange);
        }
    }
}
