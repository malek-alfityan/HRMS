using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Web.Security;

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
    string? TerminationNote)
{
    public static EmployeeResponse From(EmployeeProfile employee) => new(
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
        employee.TerminationNote);
}

[Route("api/v1/employees")]
[Authorize(Policy = Permissions.ViewEmployees)]
[Tags("Employees")]
public class EmployeesApiController(IEmployeeDirectory directory, ICurrentUser currentUser) : ApiControllerBase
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
        await directory.FindAsync(id, cancellationToken) is { } employee ? Ok(EmployeeResponse.From(employee)) : NotFound();
}
