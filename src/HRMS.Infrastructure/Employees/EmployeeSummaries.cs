using HRMS.Application.Employees.Contracts;
using HRMS.Domain.Employees;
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

    public Task<int?> FindWorkingEmployeeIdAsync(string userId, CancellationToken cancellationToken = default) =>
        db.Employees
            .Where(e => e.IdentityUserId == userId
                && (e.EmploymentStatus == EmploymentStatus.Active || e.EmploymentStatus == EmploymentStatus.Probation))
            .Select(e => (int?)e.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<EmployeeContacts> GetContactsAsync(int employeeId, CancellationToken cancellationToken = default) =>
        db.Employees
            .Where(e => e.Id == employeeId)
            .Select(e => new EmployeeContacts(
                e.FirstNameEn + " " + e.LastNameEn,
                e.IdentityUserId,
                db.Employees.Where(m => m.Id == e.ManagerEmployeeId).Select(m => m.IdentityUserId).SingleOrDefault()))
            .SingleAsync(cancellationToken);

    public Task<bool> IsSignInBlockedAsync(string userId, CancellationToken cancellationToken = default) =>
        db.Employees
            .IgnoreQueryFilters()
            .AnyAsync(
                e => e.IdentityUserId == userId
                    && (e.IsDeleted
                        || e.EmploymentStatus == EmploymentStatus.Suspended
                        || e.EmploymentStatus == EmploymentStatus.Terminated),
                cancellationToken);
}
