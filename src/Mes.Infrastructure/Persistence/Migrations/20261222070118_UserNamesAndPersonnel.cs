using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserNamesAndPersonnel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Girişte artık kullanıcı adı yazılır: e-posta biçimindeki adların '@' öncesi kalır (AMakine1@example.com -> AMakine1).
            // En başta: ad çakışırsa benzersizlik kuralı burada durdurur, tablolar yarım değişmez.
            migrationBuilder.Sql("""
                UPDATE Users
                SET NormalizedUserName = UPPER(SUBSTRING_INDEX(UserName, '@', 1)), UserName = SUBSTRING_INDEX(UserName, '@', 1)
                WHERE UserName LIKE '%@%';
                """);

            migrationBuilder.AddColumn<int>(
                name: "PersonnelId",
                table: "ProductionRecords",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PersonnelId",
                table: "MachineStarts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EndedByName",
                table: "DowntimeRecords",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "PersonnelId",
                table: "DowntimeRecords",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Personnel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    FullName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Personnel", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionRecords_PersonnelId",
                table: "ProductionRecords",
                column: "PersonnelId");

            migrationBuilder.CreateIndex(
                name: "IX_MachineStarts_PersonnelId",
                table: "MachineStarts",
                column: "PersonnelId");

            migrationBuilder.CreateIndex(
                name: "IX_DowntimeRecords_PersonnelId",
                table: "DowntimeRecords",
                column: "PersonnelId");

            migrationBuilder.CreateIndex(
                name: "IX_Personnel_FullName",
                table: "Personnel",
                column: "FullName",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DowntimeRecords_Personnel_PersonnelId",
                table: "DowntimeRecords",
                column: "PersonnelId",
                principalTable: "Personnel",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MachineStarts_Personnel_PersonnelId",
                table: "MachineStarts",
                column: "PersonnelId",
                principalTable: "Personnel",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionRecords_Personnel_PersonnelId",
                table: "ProductionRecords",
                column: "PersonnelId",
                principalTable: "Personnel",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Users SET UserName = Email, NormalizedUserName = NormalizedEmail WHERE Email IS NOT NULL;");

            migrationBuilder.DropForeignKey(
                name: "FK_DowntimeRecords_Personnel_PersonnelId",
                table: "DowntimeRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_MachineStarts_Personnel_PersonnelId",
                table: "MachineStarts");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductionRecords_Personnel_PersonnelId",
                table: "ProductionRecords");

            migrationBuilder.DropTable(
                name: "Personnel");

            migrationBuilder.DropIndex(
                name: "IX_ProductionRecords_PersonnelId",
                table: "ProductionRecords");

            migrationBuilder.DropIndex(
                name: "IX_MachineStarts_PersonnelId",
                table: "MachineStarts");

            migrationBuilder.DropIndex(
                name: "IX_DowntimeRecords_PersonnelId",
                table: "DowntimeRecords");

            migrationBuilder.DropColumn(
                name: "PersonnelId",
                table: "ProductionRecords");

            migrationBuilder.DropColumn(
                name: "PersonnelId",
                table: "MachineStarts");

            migrationBuilder.DropColumn(
                name: "EndedByName",
                table: "DowntimeRecords");

            migrationBuilder.DropColumn(
                name: "PersonnelId",
                table: "DowntimeRecords");
        }
    }
}
