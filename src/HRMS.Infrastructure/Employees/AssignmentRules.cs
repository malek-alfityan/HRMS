using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

/// <summary>Which department, position and direct manager fit together. The same for a new employee and for a transfer.</summary>
internal sealed class AssignmentRules(HrmsDbContext db)
{
    public async Task EnsureDepartmentIsActiveAsync(int departmentId, CancellationToken cancellationToken)
    {
        if (!await db.Departments.AnyAsync(d => d.Id == departmentId && d.IsActive, cancellationToken))
        {
            throw new DomainException(UserMessages.EmployeeDepartmentNotAvailable, nameof(EmployeeStartInput.DepartmentId));
        }
    }

    public async Task EnsurePositionFitsAsync(int positionId, int departmentId, CancellationToken cancellationToken)
    {
        if (!await db.Positions.AnyAsync(
                p => p.Id == positionId && p.IsActive && (p.DepartmentId == null || p.DepartmentId == departmentId),
                cancellationToken))
        {
            throw new DomainException(UserMessages.EmployeePositionNotAvailable, nameof(EmployeeStartInput.PositionId));
        }
    }

    public async Task EnsureManagerFitsAsync(int? managerId, int departmentId, CancellationToken cancellationToken)
    {
        if (managerId is not null
            && !await db.Employees.AnyAsync(
                e => e.Id == managerId
                    && e.DepartmentId == departmentId
                    && e.EmploymentStatus != EmploymentStatus.Terminated,
                cancellationToken))
        {
            throw new DomainException(UserMessages.EmployeeManagerNotAvailable, nameof(EmployeeStartInput.ManagerEmployeeId));
        }
    }
}
