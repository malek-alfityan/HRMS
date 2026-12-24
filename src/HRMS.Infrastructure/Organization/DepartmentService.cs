using HRMS.Application.Common;
using HRMS.Application.Organization;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Organization;

internal sealed class DepartmentService(HrmsDbContext db) : IDepartmentService
{
    public async Task<IReadOnlyList<DepartmentListItem>> ListAsync(
        string? search, bool? isActive, CancellationToken cancellationToken = default)
    {
        var departments = db.Departments.AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            departments = departments.Where(d =>
                d.Code.Contains(text) || d.NameEn.Contains(text) || d.NameAr!.Contains(text));
        }

        if (isActive is not null)
        {
            departments = departments.Where(d => d.IsActive == isActive);
        }

        return await departments
            .OrderBy(d => d.NameEn)
            .Select(d => new DepartmentListItem(
                d.Id,
                d.Code,
                d.NameEn,
                db.Employees
                    .Where(e => e.Id == d.ManagerEmployeeId)
                    .Select(e => e.FirstNameEn + " " + e.LastNameEn)
                    .SingleOrDefault(),
                db.Employees.Count(e => e.DepartmentId == d.Id && e.EmploymentStatus != EmploymentStatus.Terminated),
                d.MaxLeavePercent,
                d.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DepartmentOption>> ListOptionsAsync(CancellationToken cancellationToken = default) =>
        await db.Departments
            .OrderBy(d => d.NameEn)
            .Select(d => new DepartmentOption(d.Id, d.NameEn, d.IsActive))
            .ToListAsync(cancellationToken);

    public Task<DepartmentDetails?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        db.Departments
            .Where(d => d.Id == id)
            .Select(d => new DepartmentDetails(
                d.Id, d.Code, d.NameEn, d.NameAr, d.Description, d.MaxLeavePercent, d.ManagerEmployeeId, d.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ManagerOption>> ListManagerOptionsAsync(int id, CancellationToken cancellationToken = default) =>
        await CurrentEmployeesOf(id)
            .OrderBy(e => e.FirstNameEn)
            .ThenBy(e => e.LastNameEn)
            .Select(e => new ManagerOption(e.Id, e.FirstNameEn + " " + e.LastNameEn, e.EmployeeNumber))
            .ToListAsync(cancellationToken);

    public async Task CreateAsync(DepartmentInput input, CancellationToken cancellationToken = default)
    {
        var department = Department.Create(input.Code, input.NameEn, input.NameAr, input.Description, input.MaxLeavePercent);
        await EnsureCodeIsFreeAsync(department, cancellationToken);

        db.Departments.Add(department);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> UpdateAsync(
        int id, DepartmentInput input, int? managerEmployeeId, bool isActive, CancellationToken cancellationToken = default)
    {
        var department = await db.Departments.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (department is null)
        {
            return false;
        }

        department.UpdateDetails(input.Code, input.NameEn, input.NameAr, input.Description, input.MaxLeavePercent);
        await EnsureCodeIsFreeAsync(department, cancellationToken);

        if (managerEmployeeId is null)
        {
            department.RemoveManager();
        }
        else if (await CurrentEmployeesOf(id).AnyAsync(e => e.Id == managerEmployeeId, cancellationToken))
        {
            department.AssignManager(managerEmployeeId.Value);
        }
        else
        {
            throw new DomainException(UserMessages.DepartmentManagerNotInDepartment, nameof(DepartmentDetails.ManagerEmployeeId));
        }

        if (isActive)
        {
            department.Activate();
        }
        else if (!await CurrentEmployeesOf(id).AnyAsync(cancellationToken))
        {
            department.Deactivate();
        }
        else
        {
            throw new DomainException(UserMessages.DepartmentHasEmployees, nameof(DepartmentDetails.IsActive));
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var department = await db.Departments.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (department is null)
        {
            return false;
        }

        // Deleted rows count too: a restored employee must not point to a deleted department.
        // The history keeps the department of employees who have since moved.
        var isUsed =
            await db.Employees.IgnoreQueryFilters().AnyAsync(e => e.DepartmentId == id, cancellationToken)
            || await db.Positions.IgnoreQueryFilters().AnyAsync(p => p.DepartmentId == id, cancellationToken)
            || await db.EmploymentHistory.IgnoreQueryFilters().AnyAsync(h => h.DepartmentId == id, cancellationToken);

        if (isUsed)
        {
            throw new DomainException(UserMessages.DepartmentInUse);
        }

        db.Departments.Remove(department); // The interceptor turns it into a soft delete.
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    // The unique index is the real guarantee; this check gives a clearer message next to the field.
    private async Task EnsureCodeIsFreeAsync(Department department, CancellationToken cancellationToken)
    {
        if (await db.Departments.AnyAsync(d => d.Code == department.Code && d.Id != department.Id, cancellationToken))
        {
            throw new DomainException(UserMessages.DepartmentCodeInUse, nameof(DepartmentInput.Code));
        }
    }

    private IQueryable<Employee> CurrentEmployeesOf(int departmentId) =>
        db.Employees.Where(e => e.DepartmentId == departmentId && e.EmploymentStatus != EmploymentStatus.Terminated);
}
