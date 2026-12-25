using HRMS.Application.LeaveManagement;
using HRMS.Application.Organization;

namespace HRMS.Web.Models;

public sealed record LeaveBalanceListViewModel(
    LeaveBalanceList List, IReadOnlyList<DepartmentOption> Departments, LeaveBalanceQuery Query, bool IsFiltered);

/// <summary>The card on My profile.</summary>
public sealed record OwnLeaveBalancesViewModel(int Year, IReadOnlyList<OwnLeaveBalance> Balances);
