using HRMS.Domain.Employees;

namespace HRMS.Application.Employees;

/// <summary>The details that can be typed when adding an employee and changed later.</summary>
public sealed record EmployeeDetailsInput(
    string FirstNameEn,
    string LastNameEn,
    string? FirstNameAr,
    string? LastNameAr,
    string WorkEmail,
    string? Phone,
    string? WorkLocation,
    EmploymentType EmploymentType,
    DateOnly? ContractEndDate);

/// <summary>Where a new employee starts. Later changes go through a transfer or promotion, which keeps the history.</summary>
public sealed record EmployeeStartInput(
    DateOnly HireDate, EmploymentStatus Status, int DepartmentId, int PositionId, int? ManagerEmployeeId);

/// <param name="Content">Must support seeking: the first bytes are read to check the type, then all of it is saved.</param>
public sealed record PhotoUpload(Stream Content);

/// <param name="RowVersion">Which version of the record the user opened. Send it back when saving.</param>
public sealed record EmployeeForEdit(string EmployeeNumber, EmployeeDetailsInput Details, bool HasPhoto, byte[] RowVersion);

/// <summary>Adding and editing employees (FR-02). A broken rule throws DomainException with a message for the user.</summary>
public interface IEmployeeService
{
    /// <summary>The system chooses the employee number.</summary>
    /// <returns>The id of the new employee.</returns>
    Task<int> CreateAsync(
        EmployeeDetailsInput details, EmployeeStartInput start, PhotoUpload? photo, CancellationToken cancellationToken = default);

    /// <returns>Null when there is no such employee, or their service has ended and the record is closed.</returns>
    Task<EmployeeForEdit?> FindForEditAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fails with a conflict when someone else saved the record after the user opened it.
    /// The contract end date is used only when the employee has none yet; after that it changes by renewing the contract.
    /// </summary>
    /// <param name="photo">Replaces the current photo; null keeps it.</param>
    /// <returns>False when there is no such employee.</returns>
    Task<bool> UpdateAsync(
        int id,
        EmployeeDetailsInput details,
        PhotoUpload? photo,
        bool removePhoto,
        byte[] rowVersion,
        CancellationToken cancellationToken = default);
}
