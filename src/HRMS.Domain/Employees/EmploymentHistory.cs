using HRMS.Domain.Common;

namespace HRMS.Domain.Employees;

/// <summary>
/// One period of an employee's job: department, position and manager from StartDate to EndDate.
/// The current row has no EndDate. Rows are created and closed only by <see cref="Employee"/>.
/// </summary>
public sealed class EmploymentHistory : Entity
{
    // Used by Employee and by EF Core; the parameter names match the properties.
    internal EmploymentHistory(
        int departmentId,
        int positionId,
        int? managerEmployeeId,
        DateOnly startDate,
        EmploymentChangeReason changeReason)
    {
        DepartmentId = departmentId;
        PositionId = positionId;
        ManagerEmployeeId = managerEmployeeId;
        StartDate = startDate;
        ChangeReason = changeReason;
    }

    public int EmployeeId { get; private set; }

    public int DepartmentId { get; private set; }

    public int PositionId { get; private set; }

    public int? ManagerEmployeeId { get; private set; }

    public DateOnly StartDate { get; private set; }

    /// <summary>Last day of this period (inclusive). Null while the period is current.</summary>
    public DateOnly? EndDate { get; private set; }

    public EmploymentChangeReason ChangeReason { get; private set; }

    public bool IsCurrent => EndDate is null;

    internal void Close(DateOnly endDate) => EndDate = endDate;
}
