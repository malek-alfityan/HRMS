using HRMS.Application.Organization;
using HRMS.Web.Models;

namespace HRMS.Web.Services;

/// <summary>The positions and managers that a form can offer for a department. The use cases check the choice again.</summary>
public sealed class AssignmentOptions(IPositionService positions, IDepartmentService departments)
{
    /// <param name="exceptEmployeeId">The employee being moved, who cannot be their own manager.</param>
    public async Task<AssignmentOptionsViewModel> LoadAsync(
        int departmentId, int? exceptEmployeeId, CancellationToken cancellationToken)
    {
        var positionOptions = await positions.ListOptionsAsync(departmentId, cancellationToken);
        var managerOptions = await departments.ListManagerOptionsAsync(departmentId, cancellationToken);

        return new AssignmentOptionsViewModel(
            [.. positionOptions.Select(p => new SelectOption(p.Id, p.Title))],
            [.. managerOptions
                .Where(m => m.EmployeeId != exceptEmployeeId)
                .Select(m => new SelectOption(m.EmployeeId, $"{m.Name}, {m.EmployeeNumber}"))]);
    }
}
