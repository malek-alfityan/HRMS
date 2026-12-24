using HRMS.Application.Employees.Contracts;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.Employees;

internal sealed class EmployeeSummaries(HrmsDbContext db) : IEmployeeSummaries
{
    public Task<EmployeeSummary?> FindByUserIdAsync(string userId, CancellationToken cancellationToken = default) =>
        (from employee in db.Employees
         join department in db.Departments on employee.DepartmentId equals department.Id
         join position in db.Positions on employee.PositionId equals position.Id
         where employee.IdentityUserId == userId
         select new EmployeeSummary(
             employee.EmployeeNumber,
             employee.FirstNameEn,
             employee.LastNameEn,
             department.NameEn,
             position.TitleEn,
             db.Employees
                 .Where(manager => manager.Id == employee.ManagerEmployeeId)
                 .Select(manager => manager.FirstNameEn + " " + manager.LastNameEn)
                 .SingleOrDefault(),
             employee.HireDate))
        .SingleOrDefaultAsync(cancellationToken);
}
