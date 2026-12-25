using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HRMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProtectWorkSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "WorkSettings",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            // The system cannot work without this row, so it does not depend on the development sample data.
            // The agreed defaults: 08:00 to 17:00, 15 minutes late, 15 minutes early, Friday (32) and Saturday (64) off.
            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM [WorkSettings])
                    INSERT INTO [WorkSettings] ([WorkStart], [WorkEnd], [LateGraceMinutes], [EarlyArrivalMinutes], [WeekendDays], [CreatedAtUtc])
                    VALUES ('08:00', '17:00', 15, 15, 96, SYSUTCDATETIME());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "WorkSettings");
        }
    }
}
