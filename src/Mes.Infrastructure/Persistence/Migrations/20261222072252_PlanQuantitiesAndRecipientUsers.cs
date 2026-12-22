using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlanQuantitiesAndRecipientUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Hat seçimi artık alıcının bağlı olduğu kullanıcının erişim alanından gelir.
            migrationBuilder.DropTable(
                name: "ReportRecipientLines");

            migrationBuilder.DropColumn(
                name: "Title",
                table: "ReportRecipients");

            // Tarihsiz eski plan satırları içinde bulunulan aya sayılır.
            migrationBuilder.Sql("""
                UPDATE ProductionPlanItems
                SET StartDate = DATE_FORMAT(CURDATE(), '%Y-%m-01'), EndDate = LAST_DAY(CURDATE())
                WHERE StartDate IS NULL OR EndDate IS NULL;
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "ReportRecipients",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "StartDate",
                table: "ProductionPlanItems",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1),
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "EndDate",
                table: "ProductionPlanItems",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1),
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "ProductionPlanItems",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Weekly")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "PlannedQuantity",
                table: "ProductionPlanItems",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_ReportRecipients_UserId",
                table: "ReportRecipients",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_ReportRecipients_Users_UserId",
                table: "ReportRecipients",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ReportRecipients_Users_UserId",
                table: "ReportRecipients");

            migrationBuilder.DropIndex(
                name: "IX_ReportRecipients_UserId",
                table: "ReportRecipients");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "ReportRecipients");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ProductionPlanItems");

            migrationBuilder.DropColumn(
                name: "PlannedQuantity",
                table: "ProductionPlanItems");

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "ReportRecipients",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "StartDate",
                table: "ProductionPlanItems",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "EndDate",
                table: "ProductionPlanItems",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.CreateTable(
                name: "ReportRecipientLines",
                columns: table => new
                {
                    RecipientId = table.Column<int>(type: "int", nullable: false),
                    LineId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportRecipientLines", x => new { x.RecipientId, x.LineId });
                    table.ForeignKey(
                        name: "FK_ReportRecipientLines_ProductionLines_LineId",
                        column: x => x.LineId,
                        principalTable: "ProductionLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReportRecipientLines_ReportRecipients_RecipientId",
                        column: x => x.RecipientId,
                        principalTable: "ReportRecipients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ReportRecipientLines_LineId",
                table: "ReportRecipientLines",
                column: "LineId");
        }
    }
}
