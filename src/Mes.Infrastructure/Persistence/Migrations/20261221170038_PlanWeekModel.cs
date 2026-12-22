using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlanWeekModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Eski plan satırları (tarih + miktar modeli) yeni hafta modeline anlamlı dönüşmez; demo verisidir,
            // tablo boşalınca seeder yenisini üretir. Sabit migration komutu, kullanıcı girdisi yok.
            migrationBuilder.Sql("DELETE FROM `ProductionPlanItems`;");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductionPlanItems_Products_ProductId",
                table: "ProductionPlanItems");

            migrationBuilder.DropIndex(
                name: "IX_ProductionPlanItems_ProductId",
                table: "ProductionPlanItems");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "ProductionPlanItems");

            migrationBuilder.RenameColumn(
                name: "Quantity",
                table: "ProductionPlanItems",
                newName: "WeekNumber");

            migrationBuilder.RenameColumn(
                name: "ProductId",
                table: "ProductionPlanItems",
                newName: "CapacityPerShift");

            // MySQL: LineId yabancı anahtarı bir index ister; yenisi oluşmadan eskisi silinemez.
            migrationBuilder.CreateIndex(
                name: "IX_ProductionPlanItems_LineId_WeekNumber",
                table: "ProductionPlanItems",
                columns: new[] { "LineId", "WeekNumber" });

            migrationBuilder.DropIndex(
                name: "IX_ProductionPlanItems_LineId_PlannedDate",
                table: "ProductionPlanItems");

            migrationBuilder.DropColumn(
                name: "PlannedDate",
                table: "ProductionPlanItems");

            migrationBuilder.AddColumn<DateOnly>(
                name: "EndDate",
                table: "ProductionPlanItems",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProductName",
                table: "ProductionPlanItems",
                type: "varchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateOnly>(
                name: "StartDate",
                table: "ProductionPlanItems",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProductionPlanItems_LineId_WeekNumber",
                table: "ProductionPlanItems");

            migrationBuilder.DropColumn(
                name: "EndDate",
                table: "ProductionPlanItems");

            migrationBuilder.DropColumn(
                name: "ProductName",
                table: "ProductionPlanItems");

            migrationBuilder.DropColumn(
                name: "StartDate",
                table: "ProductionPlanItems");

            migrationBuilder.RenameColumn(
                name: "WeekNumber",
                table: "ProductionPlanItems",
                newName: "Quantity");

            migrationBuilder.RenameColumn(
                name: "CapacityPerShift",
                table: "ProductionPlanItems",
                newName: "ProductId");

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "ProductionPlanItems",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateOnly>(
                name: "PlannedDate",
                table: "ProductionPlanItems",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.CreateIndex(
                name: "IX_ProductionPlanItems_LineId_PlannedDate",
                table: "ProductionPlanItems",
                columns: new[] { "LineId", "PlannedDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionPlanItems_ProductId",
                table: "ProductionPlanItems",
                column: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionPlanItems_Products_ProductId",
                table: "ProductionPlanItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
