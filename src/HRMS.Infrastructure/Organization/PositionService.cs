using HRMS.Application.Common;
using HRMS.Application.Organization;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Organization;

internal sealed class PositionService(HrmsDbContext db) : IPositionService
{
    public async Task<IReadOnlyList<PositionListItem>> ListAsync(
        string? search, int? departmentId, bool? isActive, CancellationToken cancellationToken = default)
    {
        var positions = db.Positions.AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            positions = positions.Where(p =>
                p.Code.Contains(text) || p.TitleEn.Contains(text) || p.TitleAr!.Contains(text));
        }

        if (departmentId is not null)
        {
            positions = positions.Where(p => p.DepartmentId == departmentId);
        }

        if (isActive is not null)
        {
            positions = positions.Where(p => p.IsActive == isActive);
        }

        return await positions
            .OrderBy(p => p.TitleEn)
            .Select(p => new PositionListItem(
                p.Id,
                p.Code,
                p.TitleEn,
                p.Grade,
                db.Departments.Where(d => d.Id == p.DepartmentId).Select(d => d.NameEn).SingleOrDefault(),
                p.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PositionOption>> ListOptionsAsync(int departmentId, CancellationToken cancellationToken = default) =>
        await db.Positions
            .Where(p => p.IsActive && (p.DepartmentId == null || p.DepartmentId == departmentId))
            .OrderBy(p => p.TitleEn)
            .Select(p => new PositionOption(p.Id, p.TitleEn))
            .ToListAsync(cancellationToken);

    public Task<PositionDetails?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        db.Positions
            .Where(p => p.Id == id)
            .Select(p => new PositionDetails(
                p.Id, p.Code, p.TitleEn, p.TitleAr, p.Description, p.Grade, p.DepartmentId, p.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task CreateAsync(PositionInput input, CancellationToken cancellationToken = default)
    {
        var position = Position.Create(
            input.Code, input.TitleEn, input.TitleAr, input.Description, input.Grade, input.DepartmentId);
        await EnsureCodeIsFreeAsync(position, cancellationToken);
        await EnsureDepartmentIsActiveAsync(input.DepartmentId, cancellationToken);

        db.Positions.Add(position);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> UpdateAsync(
        int id, PositionInput input, bool isActive, CancellationToken cancellationToken = default)
    {
        var position = await db.Positions.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (position is null)
        {
            return false;
        }

        // An unchanged department is not checked, so a position of an inactive department can still be edited.
        if (input.DepartmentId != position.DepartmentId)
        {
            await EnsureDepartmentIsActiveAsync(input.DepartmentId, cancellationToken);
            await EnsureNotHeldOutsideAsync(id, input.DepartmentId, cancellationToken);
        }

        position.UpdateDetails(
            input.Code, input.TitleEn, input.TitleAr, input.Description, input.Grade, input.DepartmentId);
        await EnsureCodeIsFreeAsync(position, cancellationToken);

        if (isActive)
        {
            position.Activate();
        }
        else
        {
            position.Deactivate();
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var position = await db.Positions.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (position is null)
        {
            return false;
        }

        // Deleted rows count too: a restored employee must not point to a deleted position.
        // The history keeps the position of employees who have since moved.
        var isUsed =
            await db.Employees.IgnoreQueryFilters().AnyAsync(e => e.PositionId == id, cancellationToken)
            || await db.EmploymentHistory.IgnoreQueryFilters().AnyAsync(h => h.PositionId == id, cancellationToken);

        if (isUsed)
        {
            throw new DomainException(UserMessages.PositionInUse);
        }

        db.Positions.Remove(position); // The interceptor turns it into a soft delete.
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    // The unique index is the real guarantee; this check gives a clearer message next to the field.
    private async Task EnsureCodeIsFreeAsync(Position position, CancellationToken cancellationToken)
    {
        if (await db.Positions.AnyAsync(p => p.Code == position.Code && p.Id != position.Id, cancellationToken))
        {
            throw new DomainException(UserMessages.PositionCodeInUse, nameof(PositionInput.Code));
        }
    }

    private async Task EnsureDepartmentIsActiveAsync(int? departmentId, CancellationToken cancellationToken)
    {
        if (departmentId is not null
            && !await db.Departments.AnyAsync(d => d.Id == departmentId && d.IsActive, cancellationToken))
        {
            throw new DomainException(UserMessages.PositionDepartmentNotAvailable, nameof(PositionInput.DepartmentId));
        }
    }

    private async Task EnsureNotHeldOutsideAsync(int id, int? departmentId, CancellationToken cancellationToken)
    {
        if (departmentId is not null
            && await db.Employees.AnyAsync(
                e => e.PositionId == id
                    && e.DepartmentId != departmentId
                    && e.EmploymentStatus != EmploymentStatus.Terminated,
                cancellationToken))
        {
            throw new DomainException(UserMessages.PositionUsedInOtherDepartment, nameof(PositionInput.DepartmentId));
        }
    }
}
