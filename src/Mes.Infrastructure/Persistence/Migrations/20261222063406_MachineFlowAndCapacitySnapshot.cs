using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MachineFlowAndCapacitySnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CasesPerPallet",
                table: "Products",
                type: "int",
                nullable: false,
                defaultValue: 100);

            migrationBuilder.AddColumn<int>(
                name: "PiecesPerCase",
                table: "Products",
                type: "int",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "CapacityPerShift",
                table: "ProductionRecords",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // 1) Önce geçmiş: her kapanışa bugüne kadar hesapta kullanılan kapasite yazılır. Aşağıda kapasiteler değişse de
            //    geçmiş günlerin yüzdesi aynı kalır.
            migrationBuilder.Sql(
                "UPDATE ProductionRecords r JOIN MachineCapacities c ON c.MachineId = r.MachineId AND c.ProductId = r.ProductId " +
                "SET r.CapacityPerShift = c.CapacityPerShift;");

            // 2) Demo hatlarının makine sırası: besleme, dolum (ana makine), paketleme, barkod, paletleme.
            //    Boş veritabanında hiçbir satır yoktur; orada aynı düzeni seed kurar.
            migrationBuilder.Sql(
                "UPDATE Machines m JOIN ProductionLines l ON l.Id = m.LineId " +
                "SET m.Type = ELT(m.SortOrder, 'Depalletizing', 'Filling', 'Packing', 'Barcode', 'Palletizing') " +
                "WHERE l.Code IN ('A', 'B', 'C') AND m.SortOrder BETWEEN 1 AND 5;");

            // 3) Örnek ürünler: hızlar yenilenir, hat başına üçüncü ürün eklenir.
            foreach (var (line, code, name, rate, perCase) in new[]
                     {
                         ("A", "URN-101", "Ürün-101 (küçük)", 54_000, 24), ("A", "URN-102", "Ürün-102 (büyük)", 30_000, 12), ("A", "URN-103", "Ürün-103 (orta)", 42_000, 24),
                         ("B", "URN-201", "Ürün-201 (küçük)", 45_000, 24), ("B", "URN-202", "Ürün-202 (büyük)", 24_000, 12), ("B", "URN-203", "Ürün-203 (orta)", 33_000, 24),
                         ("C", "URN-301", "Ürün-301 (küçük)", 48_000, 24), ("C", "URN-302", "Ürün-302 (büyük)", 21_000, 12), ("C", "URN-303", "Ürün-303 (orta)", 39_000, 24)
                     })
            {
                migrationBuilder.Sql(
                    $"UPDATE Products SET IdealRatePerHour = {rate}, PiecesPerCase = {perCase} WHERE Code = '{code}';");
                migrationBuilder.Sql(
                    "INSERT INTO Products (Code, Name, LineId, IdealRatePerHour, PiecesPerCase, CasesPerPallet, IsActive) " +
                    $"SELECT '{code}', '{name}', l.Id, {rate}, {perCase}, 100, 1 FROM ProductionLines l " +
                    $"WHERE l.Code = '{line}' AND NOT EXISTS (SELECT 1 FROM Products p WHERE p.Code = '{code}');");
            }

            // 4) Kapasiteler yeni düzene göre hesaplanır. Ekrandan elle değiştirilmiş olanlara (denetim kaydı var) dokunulmaz.
            //    Eksik satırları (üçüncü ürün) açılışta seed ekler.
            migrationBuilder.Sql(
                "UPDATE MachineCapacities c JOIN Machines m ON m.Id = c.MachineId JOIN ProductionLines l ON l.Id = m.LineId " +
                "JOIN Products p ON p.Id = c.ProductId " +
                "SET c.Unit = CASE WHEN m.SortOrder IN (3, 4) THEN 'Case' WHEN m.SortOrder = 5 THEN 'Pallet' ELSE 'Piece' END, " +
                "c.CapacityPerShift = CASE WHEN m.SortOrder IN (3, 4) THEN p.IdealRatePerHour * 8 DIV p.PiecesPerCase " +
                "WHEN m.SortOrder = 5 THEN p.IdealRatePerHour * 8 DIV (p.PiecesPerCase * p.CasesPerPallet) ELSE p.IdealRatePerHour * 8 END " +
                "WHERE l.Code IN ('A', 'B', 'C') AND m.SortOrder BETWEEN 1 AND 5 AND p.Code LIKE 'URN-%' " +
                "AND NOT EXISTS (SELECT 1 FROM AuditLogs a WHERE a.EntityType = 'MachineCapacity' AND a.EntityId = CONCAT(c.Id));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CasesPerPallet",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PiecesPerCase",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "CapacityPerShift",
                table: "ProductionRecords");
        }
    }
}
