using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;
using HRMS.Domain.Employees;
using HRMS.Web.Models;
using HRMS.Web.Security;
using HRMS.Web.Services;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Api;

public sealed record EmployeeListRequest
{
    public const int MaxPageSize = 100;

    [Description("Part of the number, the name (English or Arabic) or the work email.")]
    public string? Search { get; init; }

    public int? DepartmentId { get; init; }

    [Description("Current is everyone whose service has not ended.")]
    public EmployeeStatusFilter Status { get; init; }

    public EmployeeSort Sort { get; init; }

    public bool Descending { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "The page must be 1 or more.")]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = "The page size must be between 1 and 100.")]
    public int PageSize { get; init; } = IEmployeeDirectory.PageSize;

    public EmployeeQuery ToQuery() => new()
    {
        Search = Search,
        DepartmentId = DepartmentId,
        Status = Status,
        Sort = Sort,
        Descending = Descending,
        Page = Page,
    };
}

public sealed record EmployeeSummaryResponse(
    int Id, string EmployeeNumber, string Name, string Department, string Position, EmploymentStatus Status, DateOnly HireDate)
{
    public static EmployeeSummaryResponse From(EmployeeListItem employee) => new(
        employee.Id,
        employee.EmployeeNumber,
        employee.Name,
        employee.Department,
        employee.Position,
        employee.Status,
        employee.HireDate);
}

/// <param name="Version">Send it back to change or delete the record. Null for users who may not edit employees.</param>
/// <param name="SuspensionReason">Only for HR and the Auditor; null for everyone else. The same for the last three values.</param>
public sealed record EmployeeResponse(
    int Id,
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string? FirstNameAr,
    string? LastNameAr,
    string WorkEmail,
    string? Phone,
    string? WorkLocation,
    string Department,
    string Position,
    string? Manager,
    EmploymentStatus Status,
    EmploymentType EmploymentType,
    DateOnly HireDate,
    DateOnly? ContractEndDate,
    DateOnly? EndDate,
    string? SuspensionReason,
    DateOnly? SuspendedUntil,
    TerminationReason? TerminationReason,
    string? TerminationNote,
    byte[]? Version)
{
    public static EmployeeResponse From(EmployeeProfile employee, bool canEdit) => new(
        employee.Id,
        employee.EmployeeNumber,
        employee.FirstName,
        employee.LastName,
        employee.FirstNameAr,
        employee.LastNameAr,
        employee.WorkEmail,
        employee.Phone,
        employee.WorkLocation,
        employee.Department,
        employee.Position,
        employee.Manager,
        employee.Status,
        employee.EmploymentType,
        employee.HireDate,
        employee.ContractEndDate,
        employee.EndDate,
        employee.SuspensionReason,
        employee.SuspendedUntil,
        employee.TerminationReason,
        employee.TerminationNote,
        canEdit ? employee.RowVersion : null);
}

/// <summary>The details that are typed when adding an employee and can be changed later.</summary>
public abstract record EmployeeDetailsRequest
{
    [Required(ErrorMessage = "Please enter the English first name.")]
    [StringLength(Employee.NameMaxLength, ErrorMessage = "The name must be {1} characters or fewer.")]
    public string? FirstName { get; init; }

    [Required(ErrorMessage = "Please enter the English last name.")]
    [StringLength(Employee.NameMaxLength, ErrorMessage = "The name must be {1} characters or fewer.")]
    public string? LastName { get; init; }

    [StringLength(Employee.NameMaxLength, ErrorMessage = "The name must be {1} characters or fewer.")]
    public string? FirstNameAr { get; init; }

    [StringLength(Employee.NameMaxLength, ErrorMessage = "The name must be {1} characters or fewer.")]
    public string? LastNameAr { get; init; }

    [Required(ErrorMessage = "Please enter the work email.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    [StringLength(Employee.WorkEmailMaxLength, ErrorMessage = "The email must be {1} characters or fewer.")]
    public string? WorkEmail { get; init; }

    [RegularExpression(EmployeeFormViewModel.PhonePattern, ErrorMessage = "Please enter a valid phone number.")]
    public string? Phone { get; init; }

    [StringLength(Employee.WorkLocationMaxLength, ErrorMessage = "The work location must be {1} characters or fewer.")]
    public string? WorkLocation { get; init; }

    // No default: a change that leaves it out must not turn a part-time employee into a full-time one.
    [Required(ErrorMessage = "Please choose the employment type.")]
    public EmploymentType? EmploymentType { get; init; }

    [Description("Used only while the employee has no contract end date. After that it changes by renewing the contract.")]
    public DateOnly? ContractEndDate { get; init; }

    public EmployeeDetailsInput ToDetails() => new(
        FirstName!, LastName!, FirstNameAr, LastNameAr, WorkEmail!, Phone, WorkLocation, EmploymentType!.Value, ContractEndDate);
}

public sealed record AddEmployeeRequest : EmployeeDetailsRequest
{
    [Required(ErrorMessage = "Please enter the hire date.")]
    public DateOnly? HireDate { get; init; }

    [Description("Probation or Active.")]
    public EmploymentStatus Status { get; init; } = EmploymentStatus.Probation;

    [Required(ErrorMessage = "Please choose a department.")]
    public int? DepartmentId { get; init; }

    [Required(ErrorMessage = "Please choose a position.")]
    public int? PositionId { get; init; }

    [Description("The id of the direct manager, who must be in the same department.")]
    public int? ManagerEmployeeId { get; init; }

    public EmployeeStartInput ToStart() =>
        new(HireDate!.Value, Status, DepartmentId!.Value, PositionId!.Value, ManagerEmployeeId);
}

public sealed record ChangeEmployeeRequest : EmployeeDetailsRequest
{
    [Description("The version that came with the employee.")]
    [Required(ErrorMessage = UserMessages.VersionRequired)]
    public byte[]? Version { get; init; }
}

/// <summary>What can be chosen when adding an employee.</summary>
/// <param name="Departments">The active departments.</param>
/// <param name="Positions">Of the chosen department; empty until one is chosen. The same for the managers.</param>
public sealed record EmployeeOptionsResponse(
    IReadOnlyList<SelectOption> Departments, IReadOnlyList<SelectOption> Positions, IReadOnlyList<SelectOption> Managers);

[Route("api/v1/employees")]
[Authorize(Policy = Permissions.ViewEmployees)]
[Tags("Employees")]
public class EmployeesApiController(
    IEmployeeDirectory directory,
    IEmployeeService employees,
    IEmployeeDeletion deletion,
    IDepartmentService departments,
    AssignmentOptions assignmentOptions,
    ICurrentUser currentUser)
    : ApiControllerBase
{
    [HttpGet]
    [EndpointSummary("The employees you may see, one page at a time")]
    [ProducesResponseType<PagedResponse<EmployeeSummaryResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> List([FromQuery] EmployeeListRequest request, CancellationToken cancellationToken) =>
        currentUser.CanListEmployees()
            ? Ok(PagedResponse<EmployeeSummaryResponse>.From(
                await directory.ListAsync(request.ToQuery(), request.PageSize, cancellationToken), EmployeeSummaryResponse.From))
            : Forbid();

    [HttpGet("{id:int}")]
    [EndpointSummary("One employee")]
    [ProducesResponseType<EmployeeResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken) =>
        await FindAsync(id, cancellationToken) is { } employee ? Ok(employee) : NotFound();

    [HttpGet("options")]
    [Authorize(Policy = Permissions.EditEmployees)]
    [EndpointSummary("The departments, positions and managers to choose from when adding an employee")]
    [ProducesResponseType<EmployeeOptionsResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<EmployeeOptionsResponse> Options(
        [Description("Choose a department to get its positions and managers.")] int? departmentId,
        CancellationToken cancellationToken)
    {
        var active = (await departments.ListOptionsAsync(cancellationToken)).Where(d => d.IsActive);
        var assignment = departmentId is null
            ? AssignmentOptionsViewModel.Empty
            : await assignmentOptions.LoadAsync(departmentId.Value, exceptEmployeeId: null, cancellationToken);

        return new([.. active.Select(d => new SelectOption(d.Id, d.Name))], assignment.Positions, assignment.Managers);
    }

    [HttpPost]
    [Authorize(Policy = Permissions.EditEmployees)]
    [EndpointSummary("Add an employee")]
    [EndpointDescription("The system chooses the employee number.")]
    [ProducesResponseType<EmployeeResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Add(AddEmployeeRequest request, CancellationToken cancellationToken)
    {
        var id = await employees.CreateAsync(request.ToDetails(), request.ToStart(), photo: null, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id }, await FindAsync(id, cancellationToken));
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Permissions.EditEmployees)]
    [EndpointSummary("Change the details of an employee")]
    [EndpointDescription(
        "Send every detail: one that is left out becomes empty. The department, position, manager and status have their own pages. "
        + "An employee whose service has ended answers 404, because the record is closed.")]
    [ProducesResponseType<EmployeeResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Change(int id, ChangeEmployeeRequest request, CancellationToken cancellationToken)
    {
        if (await employees.FindForEditAsync(id, cancellationToken) is null
            || !await employees.UpdateAsync(
                id, request.ToDetails(), photo: null, removePhoto: false, request.Version!, cancellationToken))
        {
            return NotFound();
        }

        return Ok(await FindAsync(id, cancellationToken));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Permissions.DeleteEmployees)]
    [EndpointSummary("Delete an employee who was added by mistake")]
    [EndpointDescription("Only for a short time after the record was added. Someone who leaves the company is not deleted.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Delete(
        int id,
        [FromQuery, Description("The version that came with the employee."), Required(ErrorMessage = UserMessages.VersionRequired)]
        byte[] version,
        CancellationToken cancellationToken) =>
        await deletion.DeleteAsync(id, version, cancellationToken) ? NoContent() : NotFound();

    private async Task<EmployeeResponse?> FindAsync(int id, CancellationToken cancellationToken) =>
        await directory.FindAsync(id, cancellationToken) is { } employee
            ? EmployeeResponse.From(employee, currentUser.HasPermission(Permissions.EditEmployees))
            : null;
}
