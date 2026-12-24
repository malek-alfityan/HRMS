using HRMS.Application.Common;
using HRMS.Application.Organization;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Organization;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>The position rules (FR-04) against the real database.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class PositionServiceTests : IAsyncDisposable
{
    private readonly HrmsDbContext _db;
    private readonly PositionService _service;

    public PositionServiceTests(TestDatabase database)
    {
        _db = database.CreateContext();
        _service = new PositionService(_db);
    }

    public ValueTask DisposeAsync() => _db.DisposeAsync();

    [DatabaseFact]
    public async Task List_FindsByCodeTitleDepartmentAndStatus()
    {
        var tag = UniqueCode();
        var department = await AddDepartmentAsync();
        var general = await AddPositionAsync($"A {tag}");
        var linked = await AddPositionAsync($"B {tag}", department.Id);
        linked.Deactivate();
        await _db.SaveChangesAsync();

        Assert.Equal([general.Id, linked.Id], (await _service.ListAsync(tag, null, null)).Select(p => p.Id));
        Assert.Equal([general.Id], (await _service.ListAsync(tag, null, true)).Select(p => p.Id));
        Assert.Equal([general.Id], (await _service.ListAsync(general.Code.ToLowerInvariant(), null, null)).Select(p => p.Id));

        var item = Assert.Single(await _service.ListAsync(null, department.Id, null));
        Assert.Equal((linked.Id, department.NameEn), (item.Id, item.Department));
    }

    [DatabaseFact]
    public async Task Code_MustBeUnique_UntilItsPositionIsDeleted()
    {
        var first = await AddPositionAsync();
        var second = await AddPositionAsync();

        var onCreate = await Assert.ThrowsAsync<DomainException>(() => _service.CreateAsync(Input(first.Code.ToLowerInvariant())));
        var onUpdate = await Assert.ThrowsAsync<DomainException>(() => _service.UpdateAsync(second.Id, Input(first.Code), true));

        Assert.All([onCreate, onUpdate], error => Assert.Equal((UserMessages.PositionCodeInUse, "Code"), (error.Message, error.Field)));

        _db.ChangeTracker.Clear();
        Assert.True(await _service.DeleteAsync(first.Id));
        await _service.CreateAsync(Input(first.Code));
    }

    [DatabaseFact]
    public async Task Department_MustBeActive_UnlessItIsUnchanged()
    {
        var department = await AddDepartmentAsync();
        var linked = await AddPositionAsync(departmentId: department.Id);
        var general = await AddPositionAsync();
        department.Deactivate();
        await _db.SaveChangesAsync();

        foreach (var departmentId in new[] { department.Id, int.MaxValue })
        {
            var onCreate = await Assert.ThrowsAsync<DomainException>(() => _service.CreateAsync(Input(UniqueCode(), departmentId)));
            var onUpdate = await Assert.ThrowsAsync<DomainException>(
                () => _service.UpdateAsync(general.Id, Input(general.Code, departmentId), true));

            Assert.All([onCreate, onUpdate], error => Assert.Equal(
                (UserMessages.PositionDepartmentNotAvailable, "DepartmentId"), (error.Message, error.Field)));
        }

        Assert.True(await _service.UpdateAsync(linked.Id, Input(linked.Code, department.Id), true));
    }

    [DatabaseFact]
    public async Task Department_CannotExcludeCurrentHolders()
    {
        var home = await AddDepartmentAsync();
        var other = await AddDepartmentAsync();
        var position = await AddPositionAsync();
        var holder = await AddEmployeeAsync(home, position);

        var error = await Assert.ThrowsAsync<DomainException>(
            () => _service.UpdateAsync(position.Id, Input(position.Code, other.Id), true));
        Assert.Equal((UserMessages.PositionUsedInOtherDepartment, "DepartmentId"), (error.Message, error.Field));

        Assert.True(await _service.UpdateAsync(position.Id, Input(position.Code, home.Id), true));

        // Someone who has left does not count.
        holder.Terminate(new DateOnly(2025, 6, 1), TerminationReason.Retirement);
        await _db.SaveChangesAsync();
        Assert.True(await _service.UpdateAsync(position.Id, Input(position.Code, other.Id), true));
        Assert.Equal(other.Id, (await _service.FindAsync(position.Id))!.DepartmentId);
    }

    [DatabaseFact]
    public async Task Inactive_KeepsTheCurrentHolders()
    {
        var position = await AddPositionAsync();
        var holder = await AddEmployeeAsync(await AddDepartmentAsync(), position);

        Assert.True(await _service.UpdateAsync(position.Id, Input(position.Code), isActive: false));

        Assert.False((await _service.FindAsync(position.Id))!.IsActive);
        Assert.Equal(position.Id, await _db.Employees.Where(e => e.Id == holder.Id).Select(e => e.PositionId).SingleAsync());
    }

    [DatabaseFact]
    public async Task Delete_IsRefused_WhenAnyoneEverHeldIt()
    {
        var department = await AddDepartmentAsync();
        var heldByDeleted = await AddPositionAsync();
        _db.Employees.Remove(await AddEmployeeAsync(department, heldByDeleted));

        var onlyInHistory = await AddPositionAsync();
        var promoted = await AddEmployeeAsync(department, onlyInHistory);
        promoted.ChangeAssignment(
            department.Id, (await AddPositionAsync()).Id, null, new DateOnly(2025, 6, 1), EmploymentChangeReason.Promotion);
        await _db.SaveChangesAsync();

        foreach (var used in new[] { heldByDeleted, onlyInHistory })
        {
            var error = await Assert.ThrowsAsync<DomainException>(() => _service.DeleteAsync(used.Id));
            Assert.Equal(UserMessages.PositionInUse, error.Message);
        }
    }

    [DatabaseFact]
    public async Task Delete_HidesAnUnusedPosition_ButKeepsTheRow()
    {
        var position = await AddPositionAsync();

        Assert.True(await _service.DeleteAsync(position.Id));

        Assert.Null(await _service.FindAsync(position.Id));
        Assert.False(await _service.DeleteAsync(position.Id));
        Assert.True(await _db.Positions.IgnoreQueryFilters().AnyAsync(p => p.Id == position.Id && p.IsDeleted));
    }

    private static PositionInput Input(string code, int? departmentId = null) =>
        new(code, "Test position", null, null, "G3", departmentId);

    private async Task<Department> AddDepartmentAsync()
    {
        var department = Department.Create(UniqueCode(), "Test department");
        _db.Departments.Add(department);
        await _db.SaveChangesAsync();
        return department;
    }

    private async Task<Position> AddPositionAsync(string title = "Test position", int? departmentId = null)
    {
        var position = Position.Create(UniqueCode(), title, departmentId: departmentId);
        _db.Positions.Add(position);
        await _db.SaveChangesAsync();
        return position;
    }

    private async Task<Employee> AddEmployeeAsync(Department department, Position position)
    {
        var number = UniqueCode();
        var employee = Employee.Create(number, "Test", "User", $"{number}@test.local", new DateOnly(2025, 1, 1),
            EmploymentStatus.Active, EmploymentType.FullTime, department.Id, position.Id);
        _db.Employees.Add(employee);
        await _db.SaveChangesAsync();
        return employee;
    }

    private static string UniqueCode() => $"P{Guid.NewGuid():N}"[..12].ToUpperInvariant();
}
