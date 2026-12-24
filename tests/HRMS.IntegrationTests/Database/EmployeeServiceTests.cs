using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Domain.Common;
using HRMS.Domain.Employees;
using HRMS.Domain.Organization;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Database;

/// <summary>Adding and editing employees, and their photos (FR-02), against the real database and a temporary folder.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class EmployeeServiceTests : IAsyncDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5];

    private readonly TestDatabase _database;
    private readonly HrmsDbContext _db;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"hrms-tests-{Guid.NewGuid():N}");
    private readonly CompanyClock _clock = new(TimeProvider.System, TimeZoneInfo.Utc);

    public EmployeeServiceTests(TestDatabase database)
    {
        _database = database;
        _db = database.CreateContext();
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [DatabaseFact]
    public async Task Create_SavesEverything_WithANumberAndTheFirstHistoryRow()
    {
        var team = await AddTeamAsync();
        var manager = await AddEmployeeAsync(team);
        var details = Details() with
        {
            FirstNameAr = "سامي",
            Phone = "+962 7 0000 0000",
            EmploymentType = EmploymentType.Contract,
            ContractEndDate = new DateOnly(2026, 1, 1),
        };

        var id = await Service().CreateAsync(details, Start(team) with { ManagerEmployeeId = manager }, new PhotoUpload(new MemoryStream(Png)));

        var employee = await _db.Employees.AsNoTracking().Include(e => e.History).SingleAsync(e => e.Id == id);
        Assert.Matches("^EMP-[0-9]{4,}$", employee.EmployeeNumber);
        Assert.Equal(
            ("سامي", "+962 7 0000 0000", EmploymentType.Contract, new DateOnly(2026, 1, 1), manager),
            (employee.FirstNameAr, employee.Phone, employee.EmploymentType, employee.ContractEndDate, employee.ManagerEmployeeId));
        Assert.Equal(EmploymentChangeReason.Hire, Assert.Single(employee.History).ChangeReason);
        Assert.Equal(Png, await File.ReadAllBytesAsync(Path.Combine(_folder, employee.PhotoPath!)));
    }

    [DatabaseFact]
    public async Task Numbers_AreDifferent_EvenWhenPeopleAreAddedAtTheSameTime()
    {
        var team = await AddTeamAsync();

        var ids = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var db = _database.CreateContext();
            return await Service(db).CreateAsync(Details(), Start(team), null);
        }));

        Assert.Equal(8, await _db.Employees.Where(e => ids.Contains(e.Id)).Select(e => e.EmployeeNumber).Distinct().CountAsync());
    }

    [DatabaseFact]
    public async Task Create_RefusesAnAssignmentThatDoesNotFit()
    {
        var team = await AddTeamAsync();
        var other = await AddTeamAsync();
        var outsider = await AddEmployeeAsync(other);
        var former = await AddEmployeeAsync(team);
        (await _db.Employees.Include(e => e.History).SingleAsync(e => e.Id == former))
            .Terminate(new DateOnly(2025, 6, 1), TerminationReason.Retirement);
        var closedDepartment = await AddTeamAsync();
        (await _db.Departments.SingleAsync(d => d.Id == closedDepartment.DepartmentId)).Deactivate();
        var closedPosition = Position.Create(UniqueCode(), "Closed position");
        closedPosition.Deactivate();
        _db.Positions.Add(closedPosition);
        await _db.SaveChangesAsync();

        await AssertRefusedAsync(Start(closedDepartment), UserMessages.EmployeeDepartmentNotAvailable, "DepartmentId");
        await AssertRefusedAsync(Start(team) with { DepartmentId = int.MaxValue }, UserMessages.EmployeeDepartmentNotAvailable, "DepartmentId");
        await AssertRefusedAsync(Start(team) with { PositionId = other.PositionId }, UserMessages.EmployeePositionNotAvailable, "PositionId");
        await AssertRefusedAsync(Start(team) with { PositionId = closedPosition.Id }, UserMessages.EmployeePositionNotAvailable, "PositionId");
        await AssertRefusedAsync(Start(team) with { ManagerEmployeeId = outsider }, UserMessages.EmployeeManagerNotAvailable, "ManagerEmployeeId");
        await AssertRefusedAsync(Start(team) with { ManagerEmployeeId = former }, UserMessages.EmployeeManagerNotAvailable, "ManagerEmployeeId");
        await AssertRefusedAsync(Start(team) with { HireDate = new DateOnly(225, 1, 1) }, UserMessages.HireDateNotValid, "HireDate");
        await AssertRefusedAsync(Start(team) with { HireDate = _clock.Today.AddYears(1).AddDays(1) }, UserMessages.HireDateNotValid, "HireDate");

        async Task AssertRefusedAsync(EmployeeStartInput start, string message, string field)
        {
            var error = await Assert.ThrowsAsync<DomainException>(() => Service().CreateAsync(Details(), start, null));
            Assert.Equal((message, field), (error.Message, error.Field));
        }
    }

    [DatabaseFact]
    public async Task ContractEndDate_IsRequiredForAContract_AndMustFollowTheHireDate()
    {
        var team = await AddTeamAsync();
        var contract = Details() with { EmploymentType = EmploymentType.Contract };

        var missing = await Assert.ThrowsAsync<DomainException>(() => Service().CreateAsync(contract, Start(team), null));
        var early = await Assert.ThrowsAsync<DomainException>(
            () => Service().CreateAsync(contract with { ContractEndDate = Start(team).HireDate }, Start(team), null));

        Assert.Equal((UserMessages.ContractEndDateRequired, "ContractEndDate"), (missing.Message, missing.Field));
        Assert.Equal((UserMessages.ContractEndDateNotValid, "ContractEndDate"), (early.Message, early.Field));

        // Editing can set the first end date, but never replaces an existing one.
        var details = Details();
        var id = await Service().CreateAsync(details, Start(team), null);
        await SaveAsync(id, details with { EmploymentType = EmploymentType.Contract, ContractEndDate = new DateOnly(2026, 1, 1) });
        await SaveAsync(id, details with { ContractEndDate = new DateOnly(2030, 1, 1) });
        Assert.Equal(new DateOnly(2026, 1, 1), (await Service().FindForEditAsync(id))!.Details.ContractEndDate);
    }

    [DatabaseFact]
    public async Task WorkEmail_MustBeUnique()
    {
        var team = await AddTeamAsync();
        var first = Details();
        await Service().CreateAsync(first, Start(team), null);
        var second = Details();
        var secondId = await Service().CreateAsync(second, Start(team), null);
        var sameEmail = second with { WorkEmail = first.WorkEmail.ToUpperInvariant() };

        var onCreate = await Assert.ThrowsAsync<DomainException>(() => Service().CreateAsync(sameEmail, Start(team), null));
        var onUpdate = await Assert.ThrowsAsync<DomainException>(() => SaveAsync(secondId, sameEmail));

        Assert.All([onCreate, onUpdate], error => Assert.Equal((UserMessages.WorkEmailInUse, "WorkEmail"), (error.Message, error.Field)));
    }

    [DatabaseFact]
    public async Task Update_FailsWhenSomeoneSavedAfterTheFormWasOpened()
    {
        var details = Details();
        var id = await Service().CreateAsync(details, Start(await AddTeamAsync()), null);
        var opened = (await Service().FindForEditAsync(id))!;

        await SaveAsync(id, details with { FirstNameEn = "First" });

        await using var db = _database.CreateContext();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => Service(db).UpdateAsync(
            id, details with { FirstNameEn = "Second" }, new PhotoUpload(new MemoryStream(Png)), false, opened.RowVersion));
        Assert.Equal("First", (await Service().FindForEditAsync(id))!.Details.FirstNameEn);
        Assert.Empty(Files()); // The photo of the failed save is not left behind.
    }

    [DatabaseFact]
    public async Task Photo_IsReplacedAndRemoved_WithItsOldFile()
    {
        var details = Details();
        var id = await Service().CreateAsync(details, Start(await AddTeamAsync()), new PhotoUpload(new MemoryStream(Png)));
        Assert.EndsWith(".png", Assert.Single(Files()));

        await SaveAsync(id, details with { Phone = "0700000000" });
        Assert.EndsWith(".png", Assert.Single(Files())); // Saving other details keeps it.

        await SaveAsync(id, details, new PhotoUpload(new MemoryStream(Jpg)));
        Assert.EndsWith(".jpg", Assert.Single(Files()));

        await SaveAsync(id, details, removePhoto: true);
        Assert.Empty(Files());
        Assert.False((await Service().FindForEditAsync(id))!.HasPhoto);
    }

    [DatabaseFact]
    public async Task Photo_MustBeARealImageOfAllowedSize()
    {
        var start = Start(await AddTeamAsync());
        var large = new byte[PhotoStore.MaxBytes + 1];
        Png.CopyTo(large, 0);

        await AssertRefusedAsync(large, UserMessages.PhotoTooLarge);
        await AssertRefusedAsync("<script>alert(1)</script>"u8.ToArray(), UserMessages.PhotoNotSupported);
        await AssertRefusedAsync([], UserMessages.PhotoNotSupported);
        Assert.Empty(Files());

        async Task AssertRefusedAsync(byte[] content, string message)
        {
            await using var db = _database.CreateContext();
            var error = await Assert.ThrowsAsync<DomainException>(
                () => Service(db).CreateAsync(Details(), start, new PhotoUpload(new MemoryStream(content))));
            Assert.Equal((message, "Photo"), (error.Message, error.Field));
        }
    }

    [DatabaseFact]
    public async Task FormerEmployee_CannotBeEdited()
    {
        var details = Details();
        var id = await Service().CreateAsync(details, Start(await AddTeamAsync()), null);
        var version = (await Service().FindForEditAsync(id))!.RowVersion;
        _db.ChangeTracker.Clear();
        (await _db.Employees.Include(e => e.History).SingleAsync(e => e.Id == id))
            .Terminate(new DateOnly(2025, 6, 1), TerminationReason.Retirement);
        await _db.SaveChangesAsync();

        Assert.Null(await Service().FindForEditAsync(id));
        await Assert.ThrowsAsync<DomainException>(() => Service().UpdateAsync(id, details, null, false, version));
        Assert.False(await Service().UpdateAsync(int.MaxValue, details, null, false, version));
    }

    private EmployeeService Service(HrmsDbContext? db = null) =>
        new(db ?? _db, new AssignmentRules(db ?? _db), new PhotoStore(_folder), _clock);

    /// <summary>Opens the record and saves it, like one user with one form.</summary>
    private async Task SaveAsync(int id, EmployeeDetailsInput details, PhotoUpload? photo = null, bool removePhoto = false)
    {
        await using var db = _database.CreateContext();
        var service = Service(db);
        var opened = (await service.FindForEditAsync(id))!;
        Assert.True(await service.UpdateAsync(id, details, photo, removePhoto, opened.RowVersion));
    }

    private string[] Files() => Directory.Exists(_folder) ? Directory.GetFiles(_folder) : [];

    private async Task<int> AddEmployeeAsync(Team team) => await Service().CreateAsync(Details(), Start(team), null);

    private async Task<Team> AddTeamAsync()
    {
        var department = Department.Create(UniqueCode(), "Test department");
        _db.Departments.Add(department);
        await _db.SaveChangesAsync();
        var position = Position.Create(UniqueCode(), "Test position", departmentId: department.Id);
        _db.Positions.Add(position);
        await _db.SaveChangesAsync();
        return new Team(department.Id, position.Id);
    }

    private static EmployeeDetailsInput Details() =>
        new("Sami", "Nasser", null, null, $"{UniqueCode()}@test.local".ToLowerInvariant(), null, null, EmploymentType.FullTime, null);

    private static EmployeeStartInput Start(Team team) =>
        new(new DateOnly(2025, 1, 1), EmploymentStatus.Probation, team.DepartmentId, team.PositionId, null);

    private static string UniqueCode() => $"N{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    private sealed record Team(int DepartmentId, int PositionId);
}
