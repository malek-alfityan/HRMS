using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.Common;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveTypeService(HrmsDbContext db) : ILeaveTypeService
{
    public async Task<IReadOnlyList<LeaveTypeListItem>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.LeaveTypes
            .OrderByDescending(t => t.IsActive)
            .ThenBy(t => t.NameEn)
            .Select(t => new LeaveTypeListItem(
                t.Id, t.NameEn, t.IsPaid, t.UsesBalance, t.DefaultDaysPerYear, t.CountsTowardDepartmentLimit, t.MaxPastDays, t.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<LeaveTypeDetails?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        var isUsed = await IsUsedAsync(id, cancellationToken);

        return await db.LeaveTypes
            .Where(t => t.Id == id)
            .Select(t => new LeaveTypeDetails(
                t.Id,
                new LeaveTypeInput(
                    t.NameEn, t.NameAr, t.IsPaid, t.UsesBalance, t.DefaultDaysPerYear, t.CountsTowardDepartmentLimit, t.MaxPastDays,
                    t.DaysAfterLongService, t.IsProrated, t.CarriesOver),
                t.IsActive,
                isUsed,
                EF.Property<byte[]>(t, EntityTypeBuilderExtensions.RowVersion)))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task CreateAsync(LeaveTypeInput input, CancellationToken cancellationToken = default)
    {
        var type = LeaveType.Create(
            input.NameEn, input.NameAr, input.IsPaid, input.UsesBalance,
            input.DefaultDaysPerYear, input.CountsTowardDepartmentLimit, input.MaxPastDays,
            input.DaysAfterLongService, input.IsProrated, input.CarriesOver);
        await EnsureNameIsFreeAsync(type, cancellationToken);

        db.LeaveTypes.Add(type);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> UpdateAsync(
        int id, LeaveTypeInput input, bool isActive, byte[] rowVersion, CancellationToken cancellationToken = default)
    {
        var type = await db.LeaveTypes.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (type is null)
        {
            return false;
        }

        // Compare with the version the user opened, not with the one read just now.
        db.Entry(type).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;

        // Balances and deductions that exist were made under the old choice.
        if (input.UsesBalance != type.UsesBalance && await IsUsedAsync(id, cancellationToken))
        {
            throw new DomainException(UserMessages.LeaveTypeBalanceFixed, nameof(input.UsesBalance));
        }

        type.Update(
            input.NameEn, input.NameAr, input.IsPaid, input.UsesBalance,
            input.DefaultDaysPerYear, input.CountsTowardDepartmentLimit, input.MaxPastDays,
            input.DaysAfterLongService, input.IsProrated, input.CarriesOver);
        await EnsureNameIsFreeAsync(type, cancellationToken);

        if (isActive)
        {
            type.Activate();
        }
        else
        {
            type.Deactivate();
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var type = await db.LeaveTypes.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (type is null)
        {
            return false;
        }

        if (await IsUsedAsync(id, cancellationToken))
        {
            throw new DomainException(UserMessages.LeaveTypeInUse);
        }

        db.LeaveTypes.Remove(type); // The interceptor turns it into a soft delete.
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<bool> IsUsedAsync(int id, CancellationToken cancellationToken) =>
        await db.LeaveRequests.AnyAsync(r => r.LeaveTypeId == id, cancellationToken)
        || await db.LeaveBalances.AnyAsync(b => b.LeaveTypeId == id, cancellationToken);

    // The unique index is the real guarantee; this check gives a clearer message next to the field.
    private async Task EnsureNameIsFreeAsync(LeaveType type, CancellationToken cancellationToken)
    {
        if (await db.LeaveTypes.AnyAsync(t => t.NameEn == type.NameEn && t.Id != type.Id, cancellationToken))
        {
            throw new DomainException(UserMessages.LeaveTypeNameInUse, nameof(LeaveTypeInput.NameEn));
        }
    }
}
