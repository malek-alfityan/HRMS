using HRMS.Application.Common;
using HRMS.Application.Organization;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>The department rules (FR-03) against the real database.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DepartmentServiceTests : IAsyncDisposable
{
    private readonly HrmsDbContext _db;
    private readonly DepartmentService _service;

    public DepartmentServiceTests(TestDatabase database)
    {
        _db = database.CreateContext();
        _service = new DepartmentService(_db);
    }

    public ValueTask DisposeAsync() => _db.DisposeAsync();

    [DatabaseFact]
    public async Task List_FindsByCodeNameAndStatus_AndCountsCurrentEmployeesOnly()
    {
        var tag = UniqueCode();
        var active = await AddDepartmentAsync($"Active {tag}", "قسم التجربة");
        var inactive = await AddDepartmentAsync($"Inactive {tag}");
        inactive.Deactivate();
        var manager = await AddEmployeeAsync(active);
        var former = await AddEmployeeAsync(active);
        former.Terminate(new DateOnly(2025, 6, 1), TerminationReason.Resignation, "Moved abroad");
        active.AssignManager(manager.Id);
        await _db.SaveChangesAsync();

        Assert.Equal([active.Id, inactive.Id], (await _service.ListAsync(tag, null)).Select(d => d.Id));
        Assert.Equal([inactive.Id], (await _service.ListAsync(tag, false)).Select(d => d.Id));
        Assert.Contains(await _service.ListAsync("التجربة", null), d => d.Id == active.Id);

        var item = Assert.Single(await _service.ListAsync(active.Code.ToLowerInvariant(), true));
        Assert.Equal("Test User", item.Manager);
        Assert.Equal(1, item.EmployeeCount);
    }

    [DatabaseFact]
    public async Task Code_MustBeUnique_UntilItsDepartmentIsDeleted()
    {
        var first = await AddDepartmentAsync();
        var second = await AddDepartmentAsync();

        var onCreate = await Assert.ThrowsAsync<DomainException>(() => _service.CreateAsync(Input(first.Code.ToLowerInvariant())));
        var onUpdate = await Assert.ThrowsAsync<DomainException>(() => _service.UpdateAsync(second.Id, Input(first.Code), null, true));

        Assert.All([onCreate, onUpdate], error => Assert.Equal((UserMessages.DepartmentCodeInUse, "Code"), (error.Message, error.Field)));

        _db.ChangeTracker.Clear();
        Assert.True(await _service.DeleteAsync(first.Id));
        await _service.CreateAsync(Input(first.Code));
    }

    [DatabaseFact]
    public async Task Manager_MustBeACurrentEmployeeOfTheDepartment()
    {
        var department = await AddDepartmentAsync();
        var member = await AddEmployeeAsync(department);
        var former = await AddEmployeeAsync(department);
        former.Terminate(new DateOnly(2025, 6, 1), TerminationReason.Retirement);
        var outsider = await AddEmployeeAsync(await AddDepartmentAsync());
        await _db.SaveChangesAsync();

        Assert.Equal([member.Id], (await _service.ListManagerOptionsAsync(department.Id)).Select(o => o.EmployeeId));

        foreach (var wrong in new[] { former, outsider })
        {
            var error = await Assert.ThrowsAsync<DomainException>(
                () => _service.UpdateAsync(department.Id, Input(department.Code), wrong.Id, true));
            Assert.Equal((UserMessages.DepartmentManagerNotInDepartment, "ManagerEmployeeId"), (error.Message, error.Field));
        }

        Assert.True(await _service.UpdateAsync(department.Id, Input(department.Code), member.Id, true));
        Assert.Equal(member.Id, (await _service.FindAsync(department.Id))!.ManagerEmployeeId);

        Assert.True(await _service.UpdateAsync(department.Id, Input(department.Code), null, true));
        Assert.Null((await _service.FindAsync(department.Id))!.ManagerEmployeeId);
    }

    [DatabaseFact]
    public async Task Department_BecomesInactive_OnlyAfterItsEmployeesLeave()
    {
        var department = await AddDepartmentAsync();
        var employee = await AddEmployeeAsync(department);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => _service.UpdateAsync(department.Id, Input(department.Code), null, isActive: false));
        Assert.Equal((UserMessages.DepartmentHasEmployees, "IsActive"), (error.Message, error.Field));

        employee.Terminate(new DateOnly(2025, 6, 1), TerminationReason.Retirement);
        await _db.SaveChangesAsync();
        Assert.True(await _service.UpdateAsync(department.Id, Input(department.Code), null, isActive: false));
        Assert.False((await _service.FindAsync(department.Id))!.IsActive);
    }

    [DatabaseFact]
    public async Task Delete_IsRefused_WhenAnythingWasEverLinked()
    {
        var withDeletedEmployee = await AddDepartmentAsync();
        _db.Employees.Remove(await AddEmployeeAsync(withDeletedEmployee));

        var withPosition = await AddDepartmentAsync();
        _db.Positions.Add(Position.Create(UniqueCode(), "Linked position", departmentId: withPosition.Id));

        var onlyInHistory = await AddDepartmentAsync();
        var moved = await AddEmployeeAsync(onlyInHistory);
        moved.ChangeAssignment((await AddDepartmentAsync()).Id, moved.PositionId, null, new DateOnly(2025, 6, 1), EmploymentChangeReason.Transfer);
        await _db.SaveChangesAsync();

        foreach (var used in new[] { withDeletedEmployee, withPosition, onlyInHistory })
        {
            var error = await Assert.ThrowsAsync<DomainException>(() => _service.DeleteAsync(used.Id));
            Assert.Equal(UserMessages.DepartmentInUse, error.Message);
        }
    }

    [DatabaseFact]
    public async Task Delete_HidesAnUnusedDepartment_ButKeepsTheRow()
    {
        var department = await AddDepartmentAsync();

        Assert.True(await _service.DeleteAsync(department.Id));

        Assert.Null(await _service.FindAsync(department.Id));
        Assert.False(await _service.DeleteAsync(department.Id));
        Assert.True(await _db.Departments.IgnoreQueryFilters().AnyAsync(d => d.Id == department.Id && d.IsDeleted));
    }

    private static DepartmentInput Input(string code) => new(code, "Test department", null, null, 20);

    private async Task<Department> AddDepartmentAsync(string name = "Test department", string? nameAr = null)
    {
        var department = Department.Create(UniqueCode(), name, nameAr);
        _db.Departments.Add(department);
        await _db.SaveChangesAsync();
        return department;
    }

    private async Task<Employee> AddEmployeeAsync(Department department)
    {
        var position = Position.Create(UniqueCode(), "Test position");
        _db.Positions.Add(position);
        await _db.SaveChangesAsync();

        var number = UniqueCode();
        var employee = Employee.Create(number, "Test", "User", $"{number}@test.local", new DateOnly(2025, 1, 1),
            EmploymentStatus.Active, EmploymentType.FullTime, department.Id, position.Id);
        _db.Employees.Add(employee);
        await _db.SaveChangesAsync();
        return employee;
    }

    private static string UniqueCode() => $"S{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
