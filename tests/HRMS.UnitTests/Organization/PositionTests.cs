using HRMS.Domain.Common;
using HRMS.Domain.Organization;

namespace HRMS.UnitTests.Organization;

public class PositionTests
{
    [Fact]
    public void Create_WithoutDepartment_IsCompanyWide()
    {
        var position = Position.Create("sec", "Secretary");

        Assert.Equal("SEC", position.Code);
        Assert.Null(position.DepartmentId);
        Assert.True(position.IsActive);
    }

    [Fact]
    public void Create_WithDepartment_KeepsDepartmentId()
    {
        var position = Position.Create("ACC", "Accountant", grade: "G3", departmentId: 4);

        Assert.Equal(4, position.DepartmentId);
        Assert.Equal("G3", position.Grade);
    }

    [Fact]
    public void Create_RejectsInvalidDepartmentId()
    {
        Assert.Throws<DomainException>(() => Position.Create("ACC", "Accountant", departmentId: 0));
    }

    [Fact]
    public void Create_RejectsMissingTitle()
    {
        Assert.Throws<DomainException>(() => Position.Create("ACC", " "));
    }

    [Fact]
    public void UpdateDetails_CanUnlinkDepartment()
    {
        var position = Position.Create("ACC", "Accountant", departmentId: 4);

        position.UpdateDetails("ACC", "Senior Accountant", null, null, "G4", null);

        Assert.Equal("Senior Accountant", position.TitleEn);
        Assert.Null(position.DepartmentId);
    }
}
