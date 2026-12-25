using System.Security.Cryptography;
using System.Text.Json;

namespace HRMS.Application.LeaveManagement;

/// <summary>One balance that will be added, or completed after probation.</summary>
/// <param name="EntitledDays">The days of the year when this is saved, without the carried over days.</param>
/// <param name="DaysBefore">Null for a new balance; otherwise the days the employee had during probation.</param>
public sealed record LeaveBalanceChange(
    int EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    int LeaveTypeId,
    string LeaveType,
    decimal EntitledDays,
    decimal CarriedOverDays,
    decimal? DaysBefore,
    bool IsLimitedByProbation);

/// <summary>What generating the balances of a year will do. Nothing is saved yet.</summary>
public sealed record LeaveBalancePlan(int Year, IReadOnlyList<LeaveBalanceChange> Changes)
{
    /// <summary>Two plans have the same checksum only when they do exactly the same.</summary>
    public string Checksum => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Year, Changes })));
}

/// <summary>
/// The balances of the current year (UC-22), for active employees and employees on probation.
/// It can run again at any time: it adds what is missing and never changes a complete balance.
/// </summary>
public interface ILeaveBalanceGeneration
{
    Task<LeaveBalancePlan> PlanAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves the plan the user confirmed, all or nothing.</summary>
    /// <param name="checksum">Of the plan the user saw. When the data changed since then, nothing is saved.</param>
    Task GenerateAsync(string checksum, CancellationToken cancellationToken = default);
}
