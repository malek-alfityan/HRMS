using HRMS.Application.Common;
using HRMS.Application.LeaveManagement;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.LeaveManagement;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.Infrastructure.LeaveManagement;

internal sealed class LeaveBalanceGeneration(HrmsDbContext db, CompanyClock clock) : ILeaveBalanceGeneration
{
    private const int NextYearOpensInMonth = 12;

    public IReadOnlyList<int> Years =>
        clock.Today is { Month: >= NextYearOpensInMonth, Year: var year } ? [year, year + 1] : [clock.Today.Year];

    public async Task<LeaveBalancePlan> PlanAsync(int year, CancellationToken cancellationToken = default)
    {
        if (!Years.Contains(year))
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }

        var yearEnd = new DateOnly(year, 12, 31);

        var types = await db.LeaveTypes.AsNoTracking()
            .Where(t => t.UsesBalance && t.IsActive)
            .OrderBy(t => t.NameEn)
            .ToListAsync(cancellationToken);

        var employees = await db.Employees.AsNoTracking()
            .Working()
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
                var lastYear = balances.GetValueOrDefault((employee.Id, type.Id, year - 1));

                // Until the old year is over, its unused days can still change.
                var carriedOver = type.CarriesOver && lastYear is not null && year <= clock.Today.Year
                    ? lastYear.UnusedEntitledDays
                    : current?.CarriedOverDays ?? 0;

                if (current is not null)
                {
                    if (!current.IsLimitedByProbation || isOnProbation || days < current.EntitledDays)
                    {
                        days = current.EntitledDays; // Only the end of probation adds days to an existing balance.
                    }

                    carriedOver = current.CarriedOverAfter(carriedOver);

                    if (days == current.EntitledDays && carriedOver == current.CarriedOverDays)
                    {
                        continue; // Nothing to do for this balance.
                    }
                }

                changes.Add(new LeaveBalanceChange(
                    employee.Id, employee.EmployeeNumber, employee.Name, type.Id, type.NameEn, days, carriedOver,
                    current?.EntitledDays, current?.CarriedOverDays,
                    isOnProbation && days < type.EntitledDays(year, employee.HireDate, isOnProbation: false)));
            }
        }

        return new LeaveBalancePlan(year, changes);
    }

    public async Task GenerateAsync(int year, string checksum, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // A second run at the same moment waits here. It then finds the balances of the first one, so its plan has changed.
        await db.Database.ExecuteSqlAsync($"SELECT Id FROM LeaveTypes WITH (UPDLOCK, HOLDLOCK)", cancellationToken);

        var plan = await PlanAsync(year, cancellationToken);
        if (plan.Checksum != checksum)
        {
            throw new DomainException(UserMessages.LeaveBalancesChanged);
        }

        var existing = await db.LeaveBalances
            .Where(b => b.Year == plan.Year)
            .ToDictionaryAsync(b => (b.EmployeeId, b.LeaveTypeId), cancellationToken);

        foreach (var change in plan.Changes)
        {
            if (change.IsNew)
            {
                db.LeaveBalances.Add(LeaveBalance.Create(
                    change.EmployeeId, change.LeaveTypeId, plan.Year, change.EntitledDays, change.CarriedOverDays, change.IsLimitedByProbation));
                continue;
            }

            var balance = existing[(change.EmployeeId, change.LeaveTypeId)];
            if (change.EntitledDays != balance.EntitledDays)
            {
                balance.CompleteAfterProbation(change.EntitledDays);
            }

            balance.SetCarriedOver(change.CarriedOverDays);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
