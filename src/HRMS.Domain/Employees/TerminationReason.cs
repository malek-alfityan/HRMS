namespace HRMS.Domain.Employees;

/// <summary>Why an employee's service ended.</summary>
public enum TerminationReason
{
    Resignation = 1,
    Dismissal = 2,
    ContractEnded = 3,
    Retirement = 4,
    Other = 5,
}
