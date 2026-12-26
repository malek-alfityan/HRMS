using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HRMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSuspensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Suspensions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PlannedLastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    StatusBefore = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Suspensions", x => x.Id);
                    table.CheckConstraint("CK_Suspensions_EndedOn", "[EndedOn] IS NULL OR [EndedOn] >= [StartDate]");
                    table.CheckConstraint("CK_Suspensions_PlannedLastDay", "[PlannedLastDay] IS NULL OR [PlannedLastDay] >= [StartDate]");
                    table.ForeignKey(
                        name: "FK_Suspensions_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Suspensions_EmployeeId_StartDate",
                table: "Suspensions",
                columns: new[] { "EmployeeId", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Suspensions_OneCurrentPerEmployee",
                table: "Suspensions",
                column: "EmployeeId",
                unique: true,
                filter: "[EndedOn] IS NULL");

            // Nobody wrote down when the suspensions of today started, so they start with this update.
            migrationBuilder.Sql(
                """
                INSERT INTO [Suspensions] ([EmployeeId], [StartDate], [StatusBefore], [CreatedAtUtc])
                SELECT [Id], CAST(SYSUTCDATETIME() AS date), 'Active', SYSUTCDATETIME()
                FROM [Employees]
                WHERE [EmploymentStatus] = 'Suspended';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Suspensions");
        }
    }
}
