namespace HRMS.Application.Employees.Contracts;

public enum EmployeeChangeKind
{
    /// <summary>Back from a suspension, or finished the probation.</summary>
    Activated,

    Suspended,

    ServiceEnded,

    /// <summary>Another department, position or direct manager.</summary>
    Moved,
}

/// <param name="LastWorkingDay">Only when the service ended.</param>
public sealed record EmployeeChange(int EmployeeId, EmployeeChangeKind Kind, DateOnly? LastWorkingDay = null);

/// <summary>
/// What another module must do when an employee is suspended, leaves, comes back or moves. The module implements this,
/// so Employees does not need to know Attendance or Leave. Both methods run inside the transaction of the change
/// and the caller saves after each one, so everything is saved together or not at all.
/// </summary>
public interface IEmployeeChangeHandler
{
    /// <summary>The database still has the old status and the old managers.</summary>
    Task BeforeSaveAsync(EmployeeChange change, CancellationToken cancellationToken);

    /// <summary>The database has the new status and the new managers.</summary>
    Task AfterSaveAsync(EmployeeChange change, CancellationToken cancellationToken);
}
