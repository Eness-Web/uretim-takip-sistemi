using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MachineOpsTanksPlan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MachineId",
                table: "ProductionRecords",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Unit",
                table: "ProductionRecords",
                type: "varchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Piece")
                .Annotation("MySql:CharSet", "utf8mb4");

            // Veri taşıma (tek seferlik): eski kayıtlar hat bazındaydı; hattın dolum makinesine bağlanır.
            // Uygulama kodunda ham SQL yok; bu sadece şema geçişinde mevcut satırları düzeltir.
            migrationBuilder.Sql(
                "UPDATE ProductionRecords r JOIN Machines m ON m.LineId = r.LineId AND m.Type = 'Filling' SET r.MachineId = m.Id WHERE r.MachineId = 0;");

            migrationBuilder.CreateTable(
                name: "MachineCapacities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    MachineId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    CapacityPerShift = table.Column<int>(type: "int", nullable: false),
                    Unit = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MachineCapacities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MachineCapacities_Machines_MachineId",
                        column: x => x.MachineId,
                        principalTable: "Machines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MachineCapacities_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "MachineStarts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    MachineId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    ShiftId = table.Column<int>(type: "int", nullable: false),
                    ProductionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OperatorId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    OperatorName = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsCancelled = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MachineStarts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MachineStarts_Machines_MachineId",
                        column: x => x.MachineId,
                        principalTable: "Machines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MachineStarts_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MachineStarts_Shifts_ShiftId",
                        column: x => x.ShiftId,
                        principalTable: "Shifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ProductionPlanItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    LineId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    PlannedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionPlanItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductionPlanItems_ProductionLines_LineId",
                        column: x => x.LineId,
                        principalTable: "ProductionLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionPlanItems_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Tanks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Gas = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CapacityKg = table.Column<int>(type: "int", nullable: false),
                    CurrentKg = table.Column<int>(type: "int", nullable: false),
                    PressureBar = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedByName = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tanks", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionRecords_MachineId_ProductionDate",
                table: "ProductionRecords",
                columns: new[] { "MachineId", "ProductionDate" });

            migrationBuilder.CreateIndex(
                name: "IX_MachineCapacities_MachineId_ProductId",
                table: "MachineCapacities",
                columns: new[] { "MachineId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MachineCapacities_ProductId",
                table: "MachineCapacities",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_MachineStarts_MachineId_ProductionDate_ShiftId",
                table: "MachineStarts",
                columns: new[] { "MachineId", "ProductionDate", "ShiftId" });

            migrationBuilder.CreateIndex(
                name: "IX_MachineStarts_ProductId",
                table: "MachineStarts",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_MachineStarts_ShiftId",
                table: "MachineStarts",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionPlanItems_LineId_PlannedDate",
                table: "ProductionPlanItems",
                columns: new[] { "LineId", "PlannedDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionPlanItems_ProductId",
                table: "ProductionPlanItems",
                column: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionRecords_Machines_MachineId",
                table: "ProductionRecords",
                column: "MachineId",
                principalTable: "Machines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProductionRecords_Machines_MachineId",
                table: "ProductionRecords");

            migrationBuilder.DropTable(
                name: "MachineCapacities");

            migrationBuilder.DropTable(
                name: "MachineStarts");

            migrationBuilder.DropTable(
                name: "ProductionPlanItems");

            migrationBuilder.DropTable(
                name: "Tanks");

            migrationBuilder.DropIndex(
                name: "IX_ProductionRecords_MachineId_ProductionDate",
                table: "ProductionRecords");

            migrationBuilder.DropColumn(
                name: "MachineId",
                table: "ProductionRecords");

            migrationBuilder.DropColumn(
                name: "Unit",
                table: "ProductionRecords");
        }
    }
}
