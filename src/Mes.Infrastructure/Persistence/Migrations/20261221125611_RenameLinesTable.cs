using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameLinesTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Machines_Lines_LineId",
                table: "Machines");

            migrationBuilder.DropForeignKey(
                name: "FK_MonthlyTargets_Lines_LineId",
                table: "MonthlyTargets");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductionRecords_Lines_LineId",
                table: "ProductionRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_Products_Lines_LineId",
                table: "Products");

            migrationBuilder.DropForeignKey(
                name: "FK_ReportRecipientLines_Lines_LineId",
                table: "ReportRecipientLines");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Lines",
                table: "Lines");

            migrationBuilder.RenameTable(
                name: "Lines",
                newName: "ProductionLines");

            migrationBuilder.RenameIndex(
                name: "IX_Lines_Code",
                table: "ProductionLines",
                newName: "IX_ProductionLines_Code");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ProductionLines",
                table: "ProductionLines",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Machines_ProductionLines_LineId",
                table: "Machines",
                column: "LineId",
                principalTable: "ProductionLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MonthlyTargets_ProductionLines_LineId",
                table: "MonthlyTargets",
                column: "LineId",
                principalTable: "ProductionLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionRecords_ProductionLines_LineId",
                table: "ProductionRecords",
                column: "LineId",
                principalTable: "ProductionLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Products_ProductionLines_LineId",
                table: "Products",
                column: "LineId",
                principalTable: "ProductionLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ReportRecipientLines_ProductionLines_LineId",
                table: "ReportRecipientLines",
                column: "LineId",
                principalTable: "ProductionLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Machines_ProductionLines_LineId",
                table: "Machines");

            migrationBuilder.DropForeignKey(
                name: "FK_MonthlyTargets_ProductionLines_LineId",
                table: "MonthlyTargets");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductionRecords_ProductionLines_LineId",
                table: "ProductionRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_Products_ProductionLines_LineId",
                table: "Products");

            migrationBuilder.DropForeignKey(
                name: "FK_ReportRecipientLines_ProductionLines_LineId",
                table: "ReportRecipientLines");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ProductionLines",
                table: "ProductionLines");

            migrationBuilder.RenameTable(
                name: "ProductionLines",
                newName: "Lines");

            migrationBuilder.RenameIndex(
                name: "IX_ProductionLines_Code",
                table: "Lines",
                newName: "IX_Lines_Code");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Lines",
                table: "Lines",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Machines_Lines_LineId",
                table: "Machines",
                column: "LineId",
                principalTable: "Lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MonthlyTargets_Lines_LineId",
                table: "MonthlyTargets",
                column: "LineId",
                principalTable: "Lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionRecords_Lines_LineId",
                table: "ProductionRecords",
                column: "LineId",
                principalTable: "Lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Products_Lines_LineId",
                table: "Products",
                column: "LineId",
                principalTable: "Lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ReportRecipientLines_Lines_LineId",
                table: "ReportRecipientLines",
                column: "LineId",
                principalTable: "Lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
