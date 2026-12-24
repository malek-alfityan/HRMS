using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Organization;

namespace HRMS.Web.Models;

public sealed record EmployeeListViewModel(
    PagedList<EmployeeListItem> Employees, IReadOnlyList<DepartmentOption> Departments, EmployeeQuery Query)
{
    public bool IsFiltered =>
        !string.IsNullOrWhiteSpace(Query.Search)
        || Query.DepartmentId is not null
        || Query.Status != EmployeeStatusFilter.Current;
}
