using HRMS.Application.LeaveManagement;
using HRMS.Application.Organization;

namespace HRMS.Web.Models;

public sealed record LeaveBalanceListViewModel(
    LeaveBalanceList List, IReadOnlyList<DepartmentOption> Departments, LeaveBalanceQuery Query, bool IsFiltered);

/// <summary>The card on My profile.</summary>
public sealed record OwnLeaveBalancesViewModel(int Year, IReadOnlyList<OwnLeaveBalance> Balances);

/// <param name="Years">The years to choose from. There is more than one only at the end of a year.</param>
public sealed record LeaveBalanceGenerationViewModel(LeaveBalancePlan Plan, IReadOnlyList<int> Years);
