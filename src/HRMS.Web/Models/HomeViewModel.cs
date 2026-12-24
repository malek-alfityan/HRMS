using HRMS.Application.Employees.Contracts;

namespace HRMS.Web.Models;

/// <param name="Profile">Null when the account has no employee record.</param>
public sealed record HomeViewModel(DateOnly Today, EmployeeSummary? Profile);
