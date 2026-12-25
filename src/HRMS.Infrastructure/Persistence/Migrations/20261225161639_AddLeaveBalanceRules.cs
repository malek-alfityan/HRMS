using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HRMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveBalanceRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CarriesOver",
                table: "LeaveTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "DaysAfterLongService",
                table: "LeaveTypes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsProrated",
                table: "LeaveTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsLimitedByProbation",
                table: "LeaveBalances",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Annual leave as agreed: 21 days after five years, by months, and unused days move for one year.
            // Any other choice can be made on the leave type page.
            migrationBuilder.Sql(
                """
                UPDATE LeaveTypes
                SET IsProrated = 1,
                    CarriesOver = 1,
                    DaysAfterLongService = CASE WHEN DefaultDaysPerYear <= 21 THEN 21 END
                WHERE NameEn = N'Annual' AND UsesBalance = 1 AND IsDeleted = 0
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CarriesOver",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "DaysAfterLongService",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "IsProrated",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "IsLimitedByProbation",
                table: "LeaveBalances");
        }
    }
}
