using System.ComponentModel.DataAnnotations;

using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Organization;
using HRMS.Domain.Employees;

namespace HRMS.Web.Models;

public sealed record EmployeeListViewModel(
    PagedList<EmployeeListItem> Employees, IReadOnlyList<DepartmentOption> Departments, EmployeeQuery Query)
{
    public bool IsFiltered =>
        !string.IsNullOrWhiteSpace(Query.Search)
        || Query.DepartmentId is not null
        || Query.Status != EmployeeStatusFilter.Current;
}

/// <summary>The fields that the add and edit forms share.</summary>
public abstract class EmployeeFormViewModel
{
    public const string PhonePattern = @"^\+?[0-9 ()\-]{6,19}$";

    [Display(Name = "English first name")]
    [Required(ErrorMessage = "Please enter the English first name.")]
    [StringLength(Employee.NameMaxLength, ErrorMessage = "The name must be {1} characters or fewer.")]
    public string FirstNameEn { get; set; } = string.Empty;

    [Display(Name = "English last name")]
    [Required(ErrorMessage = "Please enter the English last name.")]
    [StringLength(Employee.NameMaxLength, ErrorMessage = "The name must be {1} characters or fewer.")]
    public string LastNameEn { get; set; } = string.Empty;

    [Display(Name = "Arabic first name")]
    [StringLength(Employee.NameMaxLength, ErrorMessage = "The name must be {1} characters or fewer.")]
    public string? FirstNameAr { get; set; }

    [Display(Name = "Arabic last name")]
    [StringLength(Employee.NameMaxLength, ErrorMessage = "The name must be {1} characters or fewer.")]
    public string? LastNameAr { get; set; }

    [Display(Name = "Work email")]
    [Required(ErrorMessage = "Please enter the work email.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    [StringLength(Employee.WorkEmailMaxLength, ErrorMessage = "The email must be {1} characters or fewer.")]
    public string WorkEmail { get; set; } = string.Empty;

    [Display(Name = "Phone")]
    [RegularExpression(PhonePattern, ErrorMessage = "Please enter a valid phone number.")]
    public string? Phone { get; set; }

    [Display(Name = "Work location")]
    [StringLength(Employee.WorkLocationMaxLength, ErrorMessage = "The work location must be {1} characters or fewer.")]
    public string? WorkLocation { get; set; }

    [Display(Name = "Employment type")]
    public EmploymentType EmploymentType { get; set; } = EmploymentType.FullTime;

    [Display(Name = "Contract end date")]
    public DateOnly? ContractEndDate { get; set; }

    [Display(Name = "Photo")]
    public IFormFile? Photo { get; set; }

    public EmployeeDetailsInput ToDetails() => new(
        FirstNameEn, LastNameEn, FirstNameAr, LastNameAr, WorkEmail, Phone, WorkLocation, EmploymentType, ContractEndDate);
}

public sealed class EmployeeAddViewModel : EmployeeFormViewModel
{
    [Display(Name = "Hire date")]
    [Required(ErrorMessage = "Please enter the hire date.")]
    public DateOnly? HireDate { get; set; }

    [Display(Name = "Status")]
    public EmploymentStatus Status { get; set; } = EmploymentStatus.Probation;

    [Display(Name = "Department")]
    [Required(ErrorMessage = "Please choose a department.")]
    public int? DepartmentId { get; set; }

    [Display(Name = "Position")]
    [Required(ErrorMessage = "Please choose a position.")]
    public int? PositionId { get; set; }

    [Display(Name = "Direct manager")]
    public int? ManagerEmployeeId { get; set; }

    public EmployeeStartInput ToStart() =>
        new(HireDate!.Value, Status, DepartmentId!.Value, PositionId!.Value, ManagerEmployeeId);
}

public sealed class EmployeeEditViewModel : EmployeeFormViewModel
{
    [Display(Name = "Remove the current photo")]
    public bool RemovePhoto { get; set; }

    /// <summary>The version of the record that this form was opened with; see IEmployeeService.UpdateAsync.</summary>
    public byte[] RowVersion { get; set; } = [];

    public static EmployeeEditViewModel From(EmployeeForEdit employee) => new()
    {
        FirstNameEn = employee.Details.FirstNameEn,
        LastNameEn = employee.Details.LastNameEn,
        FirstNameAr = employee.Details.FirstNameAr,
        LastNameAr = employee.Details.LastNameAr,
        WorkEmail = employee.Details.WorkEmail,
        Phone = employee.Details.Phone,
        WorkLocation = employee.Details.WorkLocation,
        EmploymentType = employee.Details.EmploymentType,
        ContractEndDate = employee.Details.ContractEndDate,
        RowVersion = employee.RowVersion,
    };
}

public sealed record SelectOption(int Id, string Text);

/// <summary>The positions and managers of one department.</summary>
public sealed record AssignmentOptionsViewModel(IReadOnlyList<SelectOption> Positions, IReadOnlyList<SelectOption> Managers)
{
    public static AssignmentOptionsViewModel Empty { get; } = new([], []);
}
