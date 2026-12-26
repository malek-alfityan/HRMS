using System.ComponentModel;

using HRMS.Application.Identity.Contracts;
using HRMS.Application.Organization;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Api;

/// <summary>What the API tells about a department. Separate from the page, so a change to the page does not break its callers.</summary>
/// <param name="Manager">Null when the department has no manager.</param>
/// <param name="EmployeeCount">Current employees; those whose service has ended are not counted.</param>
/// <param name="MaxLeavePercent">How much of the department may be on leave on the same day.</param>
public sealed record DepartmentResponse(
    int Id, string Code, string Name, string? Manager, int EmployeeCount, int MaxLeavePercent, bool IsActive)
{
    public static DepartmentResponse From(DepartmentListItem department) => new(
        department.Id,
        department.Code,
        department.Name,
        department.Manager,
        department.EmployeeCount,
        department.MaxLeavePercent,
        department.IsActive);
}

[Route("api/v1/departments")]
[Authorize(Policy = Permissions.ManageOrganization)]
[Tags("Departments")]
public class DepartmentsApiController(IDepartmentService departments) : ApiControllerBase
{
    [HttpGet]
    [EndpointSummary("All departments by name")]
    [ProducesResponseType<IReadOnlyList<DepartmentResponse>>(StatusCodes.Status200OK, "application/json")]
    public async Task<IReadOnlyList<DepartmentResponse>> List(
        [Description("Part of the code or the name.")] string? search,
        [Description("Leave it out to get active and inactive departments.")] bool? isActive,
        CancellationToken cancellationToken) =>
        [.. (await departments.ListAsync(search, isActive, cancellationToken)).Select(DepartmentResponse.From)];
}
