namespace HRMS.Domain.Employees;

/// <summary>Why a new row was added to the employment history.</summary>
public enum EmploymentChangeReason
{
    Hire = 1,
    Promotion = 2,
    Transfer = 3,

    /// <summary>Only the direct manager changed.</summary>
    ManagerChange = 4,
}
