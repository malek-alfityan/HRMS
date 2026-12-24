using System.Globalization;

using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeService(HrmsDbContext db, PhotoStore photos, CompanyClock clock) : IEmployeeService
{
    public async Task<int> CreateAsync(
        EmployeeDetailsInput details, EmployeeStartInput start, PhotoUpload? photo, CancellationToken cancellationToken = default)
    {
        EnsureHireDateIsReasonable(start.HireDate);
        EnsureContractEndDateIsValid(details, start.HireDate, currentEndDate: null);
        await EnsureDepartmentIsActiveAsync(start.DepartmentId, cancellationToken);
        await EnsurePositionFitsAsync(start.PositionId, start.DepartmentId, cancellationToken);
        await EnsureManagerFitsAsync(start.ManagerEmployeeId, start.DepartmentId, cancellationToken);

        var employee = Employee.Create(
            await NextNumberAsync(cancellationToken),
            details.FirstNameEn,
            details.LastNameEn,
            details.WorkEmail,
            start.HireDate,
            start.Status,
            details.EmploymentType,
            start.DepartmentId,
            start.PositionId,
            start.ManagerEmployeeId,
            details.ContractEndDate);
        UpdateDetails(employee, details);
        await EnsureEmailIsFreeAsync(employee, cancellationToken);

        db.Employees.Add(employee);
        await SaveWithPhotoAsync(employee, photo, removePhoto: false, cancellationToken);
        return employee.Id;
    }

    public Task<EmployeeForEdit?> FindForEditAsync(int id, CancellationToken cancellationToken = default) =>
        db.Employees
            .Where(e => e.Id == id && e.EmploymentStatus != EmploymentStatus.Terminated)
            .Select(e => new EmployeeForEdit(
                e.EmployeeNumber,
                new EmployeeDetailsInput(
                    e.FirstNameEn, e.LastNameEn, e.FirstNameAr, e.LastNameAr,
                    e.WorkEmail, e.Phone, e.WorkLocation, e.EmploymentType, e.ContractEndDate),
                e.PhotoPath != null,
                EF.Property<byte[]>(e, EntityTypeBuilderExtensions.RowVersion)))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> UpdateAsync(
        int id,
        EmployeeDetailsInput details,
        PhotoUpload? photo,
        bool removePhoto,
        byte[] rowVersion,
        CancellationToken cancellationToken = default)
    {
        var employee = await db.Employees.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (employee is null)
        {
            return false;
        }

        // Compare with the version the user opened, not with the one read just now.
        db.Entry(employee).Property<byte[]>(EntityTypeBuilderExtensions.RowVersion).OriginalValue = rowVersion;

        EnsureContractEndDateIsValid(details, employee.HireDate, employee.ContractEndDate);
        UpdateDetails(employee, details);
        await EnsureEmailIsFreeAsync(employee, cancellationToken);

        if (employee.ContractEndDate is null && details.ContractEndDate is not null)
        {
            employee.SetFirstContractEndDate(details.ContractEndDate.Value);
        }

        await SaveWithPhotoAsync(employee, photo, removePhoto, cancellationToken);
        return true;
    }

    private static void UpdateDetails(Employee employee, EmployeeDetailsInput details) =>
        employee.UpdateDetails(
            details.FirstNameEn,
            details.LastNameEn,
            details.FirstNameAr,
            details.LastNameAr,
            details.WorkEmail,
            details.Phone,
            details.EmploymentType,
            details.WorkLocation);

    /// <summary>
    /// The disk and the database cannot share a transaction. The new file is written first and removed if the
    /// save fails; the old file is removed only after the save. So the record never points to a missing file.
    /// </summary>
    private async Task SaveWithPhotoAsync(
        Employee employee, PhotoUpload? photo, bool removePhoto, CancellationToken cancellationToken)
    {
        var oldName = employee.PhotoPath;
        var newName = photo is null ? null : await photos.SaveAsync(photo, cancellationToken);

        if (newName is not null || removePhoto)
        {
            employee.SetPhoto(newName);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch when (newName is not null)
        {
            photos.Delete(newName);
            throw;
        }

        if (oldName is not null && oldName != employee.PhotoPath)
        {
            photos.Delete(oldName);
        }
    }

    // The counter never goes back, so a number is never used twice, even after a delete.
    // It steps over numbers that already exist, such as the sample data.
    private async Task<string> NextNumberAsync(CancellationToken cancellationToken)
    {
        string number;
        do
        {
            var next = await db.Database
                .SqlQueryRaw<int>($"SELECT NEXT VALUE FOR [{HrmsDbContext.EmployeeNumberSequence}] AS [Value]")
                .ToListAsync(cancellationToken);
            number = string.Create(CultureInfo.InvariantCulture, $"EMP-{next[0]:0000}");
        }
        while (await db.Employees.IgnoreQueryFilters().AnyAsync(e => e.EmployeeNumber == number, cancellationToken));

        return number;
    }

    private void EnsureHireDateIsReasonable(DateOnly hireDate)
    {
        // Catches typing mistakes such as the year 0225 or 2205.
        if (hireDate.Year < 1950 || hireDate > clock.Today.AddYears(1))
        {
            throw new DomainException(UserMessages.HireDateNotValid, nameof(EmployeeStartInput.HireDate));
        }
    }

    private static void EnsureContractEndDateIsValid(EmployeeDetailsInput details, DateOnly hireDate, DateOnly? currentEndDate)
    {
        if (currentEndDate is not null)
        {
            return;
        }

        if (details.EmploymentType == EmploymentType.Contract && details.ContractEndDate is null)
        {
            throw new DomainException(UserMessages.ContractEndDateRequired, nameof(EmployeeDetailsInput.ContractEndDate));
        }

        if (details.ContractEndDate <= hireDate)
        {
            throw new DomainException(UserMessages.ContractEndDateNotValid, nameof(EmployeeDetailsInput.ContractEndDate));
        }
    }

    // The unique index is the real guarantee; this check gives a clearer message next to the field.
    private async Task EnsureEmailIsFreeAsync(Employee employee, CancellationToken cancellationToken)
    {
        if (await db.Employees.AnyAsync(e => e.WorkEmail == employee.WorkEmail && e.Id != employee.Id, cancellationToken))
        {
            throw new DomainException(UserMessages.WorkEmailInUse, nameof(EmployeeDetailsInput.WorkEmail));
        }
    }

    private async Task EnsureDepartmentIsActiveAsync(int departmentId, CancellationToken cancellationToken)
    {
        if (!await db.Departments.AnyAsync(d => d.Id == departmentId && d.IsActive, cancellationToken))
        {
            throw new DomainException(UserMessages.EmployeeDepartmentNotAvailable, nameof(EmployeeStartInput.DepartmentId));
        }
    }

    private async Task EnsurePositionFitsAsync(int positionId, int departmentId, CancellationToken cancellationToken)
    {
        if (!await db.Positions.AnyAsync(
                p => p.Id == positionId && p.IsActive && (p.DepartmentId == null || p.DepartmentId == departmentId),
                cancellationToken))
        {
            throw new DomainException(UserMessages.EmployeePositionNotAvailable, nameof(EmployeeStartInput.PositionId));
        }
    }

    private async Task EnsureManagerFitsAsync(int? managerId, int departmentId, CancellationToken cancellationToken)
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
