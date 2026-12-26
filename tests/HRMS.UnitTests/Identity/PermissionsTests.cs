using HRMS.Application.Identity.Contracts;

namespace HRMS.UnitTests.Identity;

public class PermissionsTests
{
    // The approved matrix, written out again on purpose: a change by mistake in Permissions.cs fails here.
    [Theory]
    [InlineData(Permissions.ManageUsers, Roles.SystemAdministrator)]
    [InlineData(Permissions.ViewEmployees, Roles.HRManager, Roles.HROfficer, Roles.DepartmentManager, Roles.Employee, Roles.Auditor)]
    [InlineData(Permissions.ViewAllEmployees, Roles.HRManager, Roles.HROfficer, Roles.Auditor)]
    [InlineData(Permissions.ViewDirectReports, Roles.DepartmentManager)]
    [InlineData(Permissions.EditEmployees, Roles.HRManager, Roles.HROfficer)]
    [InlineData(Permissions.DeleteEmployees, Roles.HRManager)]
    [InlineData(Permissions.ManageOrganization, Roles.HRManager)]
    [InlineData(Permissions.CorrectAttendance, Roles.HRManager, Roles.HROfficer)]
    [InlineData(Permissions.ManageWorkSettings, Roles.SystemAdministrator)]
    [InlineData(Permissions.ManageLeavePolicies, Roles.HRManager)]
    [InlineData(Permissions.RequestLeave, Roles.HRManager, Roles.HROfficer, Roles.DepartmentManager, Roles.Employee)]
    [InlineData(Permissions.ApproveLeave, Roles.HRManager, Roles.HROfficer, Roles.DepartmentManager)]
    [InlineData(Permissions.ApproveLeaveAsHr, Roles.HRManager, Roles.HROfficer)]
    [InlineData(Permissions.ViewReports, Roles.HRManager, Roles.HROfficer, Roles.DepartmentManager, Roles.Auditor)]
    [InlineData(Permissions.ViewLeaveReports, Roles.HRManager, Roles.DepartmentManager, Roles.Auditor)]
    [InlineData(Permissions.ViewAuditLog, Roles.SystemAdministrator, Roles.HRManager, Roles.Auditor)]
    [InlineData(Permissions.ViewAccountAudit, Roles.SystemAdministrator, Roles.Auditor)]
    [InlineData(Permissions.ViewHrAuditValues, Roles.HRManager, Roles.Auditor)]
    public void Matrix_IsAsApproved(string permission, params string[] expectedRoles)
    {
        Assert.Equal(expectedRoles.Order(), Permissions.RolesWith(permission).Order());
    }

    [Fact]
    public void EveryPermission_IsCoveredByTheMatrixTest()
    {
        Assert.Equal(18, Permissions.All.Count);
    }
}
