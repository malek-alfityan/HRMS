using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HRMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowLeaveWithoutWorkingDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveRequests_WorkingDays",
                table: "LeaveRequests");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveRequests_WorkingDays",
                table: "LeaveRequests",
                sql: "[WorkingDays] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_LeaveRequests_WorkingDays",
                table: "LeaveRequests");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LeaveRequests_WorkingDays",
                table: "LeaveRequests",
                sql: "[WorkingDays] >= 1");
        }
    }
}
