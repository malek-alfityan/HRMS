using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveBalanceGeneration(HrmsDbContext db, CompanyClock clock) : ILeaveBalanceGeneration
{
    public async Task<LeaveBalancePlan> PlanAsync(CancellationToken cancellationToken = default)
    {
        var year = clock.Today.Year;
        var yearEnd = new DateOnly(year, 12, 31);

        var types = await db.LeaveTypes.AsNoTracking()
            .Where(t => t.UsesBalance && t.IsActive)
            .OrderBy(t => t.NameEn)
            .ToListAsync(cancellationToken);

        var employees = await db.Employees.AsNoTracking()
            .Where(e => e.EmploymentStatus == EmploymentStatus.Active || e.EmploymentStatus == EmploymentStatus.Probation)
            .Where(e => e.HireDate <= yearEnd)
            .OrderBy(e => e.FirstNameEn)
            .ThenBy(e => e.LastNameEn)
            .ThenBy(e => e.Id)
            .Select(e => new { e.Id, e.EmployeeNumber, Name = e.FirstNameEn + " " + e.LastNameEn, e.HireDate, e.EmploymentStatus })
            .ToListAsync(cancellationToken);

        var balances = await db.LeaveBalances.AsNoTracking()
            .Where(b => b.Year == year || b.Year == year - 1)
            .ToDictionaryAsync(b => (b.EmployeeId, b.LeaveTypeId, b.Year), cancellationToken);

        var changes = new List<LeaveBalanceChange>();

        foreach (var employee in employees)
        {
            var isOnProbation = employee.EmploymentStatus == EmploymentStatus.Probation;

            foreach (var type in types)
            {
                var days = type.EntitledDays(year, employee.HireDate, isOnProbation);
                var current = balances.GetValueOrDefault((employee.Id, type.Id, year));
                decimal carriedOver;

                if (current is null)
                {
                    var lastYear = balances.GetValueOrDefault((employee.Id, type.Id, year - 1));
                    carriedOver = type.CarriesOver ? lastYear?.UnusedEntitledDays ?? 0 : 0;
                }
                else if (current.IsLimitedByProbation && !isOnProbation && days > current.EntitledDays)
                {
                    carriedOver = current.CarriedOverDays;
                }
                else
                {
                    continue; // This balance is complete.
                }

                changes.Add(new LeaveBalanceChange(
                    employee.Id, employee.EmployeeNumber, employee.Name, type.Id, type.NameEn, days, carriedOver, current?.EntitledDays,
                    isOnProbation && days < type.EntitledDays(year, employee.HireDate, isOnProbation: false)));
            }
        }

        return new LeaveBalancePlan(year, changes);
    }

    public async Task GenerateAsync(string checksum, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // A second run at the same moment waits here. It then finds the balances of the first one, so its plan has changed.
        await db.Database.ExecuteSqlAsync($"SELECT Id FROM LeaveTypes WITH (UPDLOCK, HOLDLOCK)", cancellationToken);

        var plan = await PlanAsync(cancellationToken);
        if (plan.Checksum != checksum)
        {
            throw new DomainException(UserMessages.LeaveBalancesChanged);
        }

        var limited = await db.LeaveBalances
            .Where(b => b.Year == plan.Year && b.IsLimitedByProbation)
            .ToDictionaryAsync(b => (b.EmployeeId, b.LeaveTypeId), cancellationToken);

        foreach (var change in plan.Changes)
        {
            if (change.DaysBefore is null)
            {
                db.LeaveBalances.Add(LeaveBalance.Create(
                    change.EmployeeId, change.LeaveTypeId, plan.Year, change.EntitledDays, change.CarriedOverDays, change.IsLimitedByProbation));
            }
            else
            {
                limited[(change.EmployeeId, change.LeaveTypeId)].CompleteAfterProbation(change.EntitledDays);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
