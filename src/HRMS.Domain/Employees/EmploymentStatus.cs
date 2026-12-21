namespace HRMS.Domain.Employees;

public enum EmploymentStatus
{
    Active = 1,
    Probation = 2,

    /// <summary>Temporary: the employee comes back with Activate.</summary>
    Suspended = 3,

    /// <summary>Permanent end of service; the reason is in <see cref="TerminationReason"/>.</summary>
    Terminated = 4,
}
