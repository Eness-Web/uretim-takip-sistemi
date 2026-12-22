using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Enes'in kararı (2026-12-21, ikinci): silme hat mühendisinde de kalsın. "DeleteOnlyForAdmin"ın kaldırdığı
    /// production.delete ve geçmişi düzeltme (production.edit-past) mevcut "Hat Mühendisi" rolüne bir kez verilir,
    /// rol açıklaması da güncellenir. Bundan sonra bu yetkiler rol ekranından verilip alınır; seed geri eklemez.
    /// Yetki satırı henüz yoksa (boş veritabanı) hiçbir şey eklenmez; o durumda seed rolü baştan doğru kurar.
    /// </summary>
    public partial class EngineerCanDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "INSERT INTO RolePermissions (RoleId, PermissionId) " +
                "SELECT r.Id, p.Id FROM Roles r JOIN Permissions p ON p.`Key` IN ('production.delete', 'production.edit-past') " +
                "WHERE r.Name = 'Hat Mühendisi' " +
                "AND NOT EXISTS (SELECT 1 FROM RolePermissions rp WHERE rp.RoleId = r.Id AND rp.PermissionId = p.Id);");

            migrationBuilder.Sql(
                "UPDATE Roles SET Description = 'Hattından sorumlu mühendis: geçmiş kayıtları düzeltir ve siler (demo).' " +
                "WHERE Name = 'Hat Mühendisi';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Geri alınmaz: yetkiler rol ekranından değiştirilebilir.
        }
    }
}
