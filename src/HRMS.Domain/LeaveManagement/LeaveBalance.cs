using HRMS.Domain.Common;

namespace HRMS.Domain.LeaveManagement;

/// <summary>
/// The days an employee has for one leave type in one year (one row per employee, type and year).
/// Days are decimal because a balance can be prorated, for example 3.5 days during probation.
/// The remaining days are calculated, never stored.
/// </summary>
public sealed class LeaveBalance : AuditableEntity
{
    public const int MinYear = 2000;
    public const int MaxYear = 2100;

    // Used by EF Core when it loads a row; the parameter names match the properties.
    private LeaveBalance(int employeeId, int leaveTypeId, int year, decimal entitledDays, decimal carriedOverDays)
    {
        EmployeeId = employeeId;
        LeaveTypeId = leaveTypeId;
        Year = year;
        EntitledDays = entitledDays;
        CarriedOverDays = carriedOverDays;
    }

    public int EmployeeId { get; private set; }

    public int LeaveTypeId { get; private set; }

    public int Year { get; private set; }

    public decimal EntitledDays { get; private set; }

    /// <summary>Days left over from last year (they expire after one more year).</summary>
    public decimal CarriedOverDays { get; private set; }

    public decimal UsedDays { get; private set; }

    public decimal RemainingDays => EntitledDays + CarriedOverDays - UsedDays;

    /// <summary>Created by the HR Manager's yearly "generate balances" action (UC-22).</summary>
    public static LeaveBalance Create(int employeeId, int leaveTypeId, int year, decimal entitledDays, decimal carriedOverDays = 0) =>
        new(
            Guard.ValidId(employeeId, "Employee"),
            Guard.ValidId(leaveTypeId, "Leave type"),
            year is >= MinYear and <= MaxYear ? year : throw new DomainException("Year is not valid."),
            NotNegative(entitledDays, "Entitled days"),
            NotNegative(carriedOverDays, "Carried over days"));

    /// <summary>Deducts approved leave days. Called in the same transaction as the HR approval.</summary>
    public void Deduct(decimal days)
    {
        if (days <= 0)
        {
            throw new DomainException("Days to deduct must be more than zero.");
        }

        if (days > RemainingDays)
        {
            throw new DomainException("The leave balance is not enough.");
        }

        UsedDays += days;
    }

    private static decimal NotNegative(decimal value, string fieldName) =>
        value >= 0 ? value : throw new DomainException($"{fieldName} cannot be negative.");
}
