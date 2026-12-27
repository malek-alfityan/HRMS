using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Employees.Contracts;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeStatusChanges(
    HrmsDbContext db, DepartmentHandover handover, EmployeeChangeSaver saver, CompanyClock clock, ICurrentUser currentUser) : IEmployeeStatusChanges
{
    public Task<bool> ActivateAsync(int employeeId, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            employee => employee.Activate(clock.Today),
            new EmployeeChange(employeeId, EmployeeChangeKind.Activated),
            cancellationToken);

    public Task<bool> SuspendAsync(
        int employeeId, string reason, DateOnly? lastDay, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            employee =>
            {
                EnsureNotOwnRecord(employee, UserMessages.OwnStatusChange);
                employee.Suspend(reason, clock.Today, lastDay);
            },
            new EmployeeChange(employeeId, EmployeeChangeKind.Suspended),
            cancellationToken);

    public Task<bool> EndServiceAsync(
        int employeeId, ServiceEnd end, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            async employee =>
            {
                EnsureNotOwnRecord(employee, UserMessages.OwnStatusChange);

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
            new EmployeeChange(employeeId, EmployeeChangeKind.ServiceEnded, end.LastWorkingDay),
            cancellationToken);

    public Task<bool> RenewContractAsync(
        int employeeId, DateOnly newContractEndDate, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            employee =>
            {
                EnsureNotOwnRecord(employee, UserMessages.OwnContractRenewal);

                // A renewal only moves forward, so a mistyped year could never be corrected.
                if (newContractEndDate > clock.Today.AddYears(EmployeeService.MaxContractYears))
                {
                    throw new DomainException(UserMessages.ContractEndDateTooFar, nameof(newContractEndDate));
                }

                employee.RenewContract(newContractEndDate);
            },
            toHandle: null, // Nothing in the other modules depends on the contract.
            cancellationToken);

    private Task<bool> ChangeAsync(
        int employeeId, byte[] rowVersion, Action<Employee> change, EmployeeChange? toHandle, CancellationToken cancellationToken) =>
        ChangeAsync(
            employeeId,
            rowVersion,
            employee =>
            {
                change(employee);
                return Task.CompletedTask;
            },
            toHandle,
            cancellationToken);

    private async Task<bool> ChangeAsync(
        int employeeId, byte[] rowVersion, Func<Employee, Task> change, EmployeeChange? toHandle, CancellationToken cancellationToken)
    {
        var employee = await db.Employees
            .Include(e => e.History)
            .Include(e => e.Suspensions.Where(s => s.EndedOn == null))
            .SingleOrDefaultAsync(e => e.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return false;
        }

        // Compare with the version the user opened, not with the one read just now.
        db.Entry(employee).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;

        await change(employee);

        if (toHandle is null)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            await saver.SaveAsync(toHandle, cancellationToken);
        }

        return true;
    }

    // Nobody should decide on themselves. Suspending yourself would also sign you out in the middle of your work.
    private void EnsureNotOwnRecord(Employee employee, string message)
    {
        if (employee.IdentityUserId is not null && employee.IdentityUserId == currentUser.UserId)
        {
            throw new DomainException(message);
        }
    }
}
