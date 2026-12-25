using System.Security.Cryptography;
using System.Text.Json;

namespace HRMS.Application.LeaveManagement;

/// <summary>One balance that will be added, completed after probation, or given its carried over days.</summary>
/// <param name="EntitledDays">The days of the year when this is saved, without the carried over days.</param>
/// <param name="DaysBefore">The entitled days as they are now; null for a new balance.</param>
/// <param name="CarriedOverBefore">The carried over days as they are now; null for a new balance.</param>
public sealed record LeaveBalanceChange(
    int EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    int LeaveTypeId,
    string LeaveType,
    decimal EntitledDays,
    decimal CarriedOverDays,
    decimal? DaysBefore,
    decimal? CarriedOverBefore,
    bool IsLimitedByProbation)
{
    public bool IsNew => DaysBefore is null;
}

/// <summary>What generating the balances of a year will do. Nothing is saved yet.</summary>
public sealed record LeaveBalancePlan(int Year, IReadOnlyList<LeaveBalanceChange> Changes)
{
    /// <summary>Two plans have the same checksum only when they do exactly the same.</summary>
    public string Checksum => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Year, Changes })));
}

/// <summary>
/// The balances of a year (UC-22), for active employees and employees on probation.
/// It can run again at any time: it adds what is missing and corrects the carried over days. The balances of the next
/// year can be made from December, so people can request leave for January. They get the carried over days when it
/// runs again in the new year, because only then the unused days of the old year are final.
/// </summary>
public interface ILeaveBalanceGeneration
{
    /// <summary>The years that can be generated now, this year first.</summary>
    IReadOnlyList<int> Years { get; }

    /// <param name="year">One of <see cref="Years"/>.</param>
    Task<LeaveBalancePlan> PlanAsync(int year, CancellationToken cancellationToken = default);

    /// <summary>Saves the plan the user confirmed, all or nothing.</summary>
    /// <param name="checksum">Of the plan the user saw. When the data changed since then, nothing is saved.</param>
    Task GenerateAsync(int year, string checksum, CancellationToken cancellationToken = default);
}
