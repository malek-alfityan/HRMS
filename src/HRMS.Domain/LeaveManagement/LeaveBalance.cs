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
    private LeaveBalance(int employeeId, int leaveTypeId, int year, decimal entitledDays, decimal carriedOverDays, bool isLimitedByProbation)
    {
        EmployeeId = employeeId;
        LeaveTypeId = leaveTypeId;
        Year = year;
        EntitledDays = entitledDays;
        CarriedOverDays = carriedOverDays;
        IsLimitedByProbation = isLimitedByProbation;
    }

    public int EmployeeId { get; private set; }

    public int LeaveTypeId { get; private set; }

    public int Year { get; private set; }

    public decimal EntitledDays { get; private set; }

    /// <summary>Days left over from last year (they expire after one more year).</summary>
    public decimal CarriedOverDays { get; private set; }

    public decimal UsedDays { get; private set; }

    /// <summary>The employee got only the days of the probation period. The rest is added after probation ends.</summary>
    public bool IsLimitedByProbation { get; private set; }

    public decimal RemainingDays => EntitledDays + CarriedOverDays - UsedDays;

    /// <summary>
    /// What may move to next year. Carried over days are used first and never move again,
    /// so only the days of this year count.
    /// </summary>
    public decimal UnusedEntitledDays => EntitledDays - Math.Max(0, UsedDays - CarriedOverDays);

    /// <summary>Created by the HR Manager's yearly "generate balances" action (UC-22).</summary>
    public static LeaveBalance Create(int employeeId, int leaveTypeId, int year, decimal entitledDays, decimal carriedOverDays = 0, bool isLimitedByProbation = false) =>
        new(
            Guard.ValidId(employeeId, "Employee"),
            Guard.ValidId(leaveTypeId, "Leave type"),
            year is >= MinYear and <= MaxYear ? year : throw new DomainException("Year is not valid."),
            NotNegative(entitledDays, "Entitled days"),
            NotNegative(carriedOverDays, "Carried over days"),
            isLimitedByProbation);

    /// <summary>Gives the rest of the year's days when probation ends.</summary>
    public void CompleteAfterProbation(decimal entitledDays)
    {
        if (!IsLimitedByProbation)
        {
            throw new DomainException("This leave balance is already complete.");
        }

        if (entitledDays < EntitledDays)
        {
            throw new DomainException("The days of a leave balance cannot be reduced.");
        }

        EntitledDays = entitledDays;
        IsLimitedByProbation = false;
    }

    /// <summary>
    /// Sets the days left over from last year when they became known or changed: balances are made in December, before
    /// last year is over. Days that were already used stay covered.
    /// </summary>
    public void SetCarriedOver(decimal days) => CarriedOverDays = CarriedOverAfter(days);

    /// <summary>What <see cref="SetCarriedOver"/> would save, for the summary before it.</summary>
    public decimal CarriedOverAfter(decimal days) =>
        Math.Max(NotNegative(days, "Carried over days"), UsedDays - EntitledDays);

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

    /// <summary>Gives back days of an approved leave that the employee will not take, because their service ended.</summary>
    public void Return(decimal days)
    {
        if (days <= 0)
        {
            throw new DomainException("Days to return must be more than zero.");
        }

        if (days > UsedDays)
        {
            throw new DomainException("More days cannot be returned than were used.");
        }

        UsedDays -= days;
    }

    private static decimal NotNegative(decimal value, string fieldName) =>
        value >= 0 ? value : throw new DomainException($"{fieldName} cannot be negative.");
}
