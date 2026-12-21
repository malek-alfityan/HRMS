using HRMS.Application.Identity.Contracts;
using HRMS.Domain.Employees;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace HRMS.IntegrationTests.Persistence;

public class IdentityModelTests
{
    private static HrmsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<HrmsDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options);

    [Fact]
    public void Model_IncludesIdentityTables()
    {
        using var db = NewContext();

        Assert.Equal("AspNetUsers", db.Model.FindEntityType(typeof(ApplicationUser))!.GetTableName());
    }

    [Fact]
    public void Employee_HasForeignKeyToUserAccount()
    {
        using var db = NewContext();

        var foreignKey = db.Model.FindEntityType(typeof(Employee))!
            .GetForeignKeys()
            .Single(fk => fk.PrincipalEntityType.ClrType == typeof(ApplicationUser));

        Assert.Equal(nameof(Employee.IdentityUserId), foreignKey.Properties.Single().Name);
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
    }

    [Fact]
    public void Roles_AreTheSixDistinctRoles()
    {
        Assert.Equal(6, Roles.All.Distinct().Count());
    }
}
