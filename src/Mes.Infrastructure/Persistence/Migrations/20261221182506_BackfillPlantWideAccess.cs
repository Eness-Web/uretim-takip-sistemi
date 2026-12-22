using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Erişim alanı gelmeden önce herkes tüm fabrikayı görüyordu. Bu davranış korunsun diye o tarihte var olan ve
    /// hiç erişim satırı olmayan kullanıcılara bir kez "tüm fabrika" verilir. Sonradan açılan kullanıcılar etkilenmez
    /// (migration tek sefer çalışır); yeni kurulumda kullanıcı olmadığı için hiçbir şey yapmaz.
    /// </summary>
    public partial class BackfillPlantWideAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "INSERT INTO UserAccessGrants (UserId, LineId, MachineId) " +
                "SELECT u.Id, NULL, NULL FROM Users u " +
                "WHERE NOT EXISTS (SELECT 1 FROM UserAccessGrants g WHERE g.UserId = u.Id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Geri alınmaz: hangi satırın bu migration'dan geldiği ayırt edilemez; erişim panelden düzenlenir.
        }
    }
}
