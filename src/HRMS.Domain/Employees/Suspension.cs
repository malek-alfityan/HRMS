using HRMS.Domain.Common;

namespace HRMS.Domain.Employees;

/// <summary>
/// One suspension of an employee. Kept after they return, so the reports know which days were not absence.
/// Rows are created and closed only by <see cref="Employee"/>; the reason stays with the employee and only while it lasts.
/// </summary>
public sealed class Suspension : AuditableEntity
{
    // Used by Employee and by EF Core; the parameter names match the properties.
    internal Suspension(DateOnly startDate, DateOnly? plannedLastDay, EmploymentStatus statusBefore)
    {
        StartDate = startDate;
        PlannedLastDay = plannedLastDay;
        StatusBefore = statusBefore;
    }

    public int EmployeeId { get; private set; }

    public DateOnly StartDate { get; private set; }

    /// <summary>The employee returns by themselves on the next day. Null when HR decides later.</summary>
    public DateOnly? PlannedLastDay { get; private set; }

    /// <summary>The first day after the suspension. Null while it lasts. The same as StartDate when it ended on the same day.</summary>
    public DateOnly? EndedOn { get; private set; }

    /// <summary>Active or Probation: what the employee returns to when the planned time is over.</summary>
    public EmploymentStatus StatusBefore { get; private set; }

    public bool IsCurrent => EndedOn is null;

    internal void End(DateOnly firstDayAfter) => EndedOn = firstDayAfter > StartDate ? firstDayAfter : StartDate;
}
