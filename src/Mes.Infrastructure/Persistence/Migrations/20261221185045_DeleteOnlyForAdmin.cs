using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Enes'in kararı (2026-12-21): kayıt silme sadece Sistem Yöneticisinde. Önceki seed "Hat Mühendisi" rolüne
    /// production.delete vermişti; bu migration o tek bağı bir kez kaldırır (seed bundan sonra vermez).
    /// Yönetici isterse panelden tekrar verebilir; migration tekrar çalışmadığı için o seçim geri alınmaz.
    /// </summary>
    public partial class DeleteOnlyForAdmin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DELETE FROM RolePermissions " +
                "WHERE PermissionId IN (SELECT Id FROM Permissions WHERE `Key` = 'production.delete') " +
                "AND RoleId IN (SELECT Id FROM Roles WHERE Name = 'Hat Mühendisi');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Geri alınmaz: yetki panelden tekrar verilebilir.
        }
    }
}
