using HRMS.Application.Employees.Contracts;
using HRMS.Infrastructure.Persistence;

namespace HRMS.Infrastructure.Employees;

/// <summary>Saves a change of an employee together with what the other modules must do about it.</summary>
internal sealed class EmployeeChangeSaver(HrmsDbContext db, IEnumerable<IEmployeeChangeHandler> handlers)
{
    public async Task SaveAsync(EmployeeChange change, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        foreach (var handler in handlers)
        {
            await handler.BeforeSaveAsync(change, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var handler in handlers)
        {
            await handler.AfterSaveAsync(change, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
