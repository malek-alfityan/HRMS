using HRMS.Application.Common;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveBalances(HrmsDbContext db, ICurrentUser currentUser, CompanyClock clock) : ILeaveBalances
{
    public async Task<LeaveBalanceList> ListAsync(LeaveBalanceQuery query, CancellationToken cancellationToken = default)
    {
        const int pageSize = ILeaveBalances.PageSize;

        var types = await db.LeaveTypes
            .Where(t => t.UsesBalance)
            .OrderByDescending(t => t.IsActive)
            .ThenBy(t => t.NameEn)
            .Select(t => new LeaveTypeOption(t.Id, t.NameEn))
            .ToListAsync(cancellationToken);
        var type = types.Find(t => t.Id == query.LeaveTypeId) ?? types.FirstOrDefault();

        var thisYear = clock.Today.Year;
        var years = await db.LeaveBalances.Select(b => b.Year).Distinct().ToListAsync(cancellationToken);
        var year = query.Year ?? thisYear;

        var typeId = type?.Id;
        var rows =
            from balance in db.LeaveBalances
            where balance.LeaveTypeId == typeId && balance.Year == year
            join employee in db.Employees on balance.EmployeeId equals employee.Id
            join department in db.Departments on employee.DepartmentId equals department.Id
            select new { Balance = balance, Employee = employee, Department = department };

        if (query.DepartmentId is not null)
        {
            rows = rows.Where(row => row.Department.Id == query.DepartmentId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = query.Search.Trim();
            rows = rows.Where(row =>
                row.Employee.EmployeeNumber.Contains(text)
                || (row.Employee.FirstNameEn + " " + row.Employee.LastNameEn).Contains(text)
                || (row.Employee.FirstNameAr + " " + row.Employee.LastNameAr).Contains(text));
        }

        var totalCount = await rows.CountAsync(cancellationToken);
        var page = Math.Clamp(query.Page, 1, PagedList<LeaveBalanceItem>.PageCountFor(totalCount, pageSize));

        var items = await rows
            .OrderBy(row => row.Employee.FirstNameEn)
            .ThenBy(row => row.Employee.LastNameEn)
            .ThenBy(row => row.Employee.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new LeaveBalanceItem(
                row.Employee.EmployeeNumber,
                row.Employee.FirstNameEn + " " + row.Employee.LastNameEn,
                row.Department.NameEn,
                row.Balance.EntitledDays,
                row.Balance.CarriedOverDays,
                row.Balance.UsedDays,
                row.Balance.EntitledDays + row.Balance.CarriedOverDays - row.Balance.UsedDays))
            .ToListAsync(cancellationToken);

        return new LeaveBalanceList(
            new PagedList<LeaveBalanceItem>(items, totalCount, page, pageSize),
            types,
            [.. years.Append(thisYear).Append(year).Distinct().OrderDescending()],
            typeId,
            year);
    }

    public async Task<IReadOnlyList<OwnLeaveBalance>> ListOwnAsync(CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId;
        if (userId is null)
        {
            return [];
        }

        var year = clock.Today.Year;

        return await (
            from balance in db.LeaveBalances
            where balance.Year == year
            join employee in db.Employees on balance.EmployeeId equals employee.Id
            where employee.IdentityUserId == userId
            join type in db.LeaveTypes on balance.LeaveTypeId equals type.Id
            orderby type.NameEn
            select new OwnLeaveBalance(
                type.NameEn,
                balance.EntitledDays,
                balance.CarriedOverDays,
                balance.EntitledDays + balance.CarriedOverDays - balance.UsedDays))
            .ToListAsync(cancellationToken);
    }
}
