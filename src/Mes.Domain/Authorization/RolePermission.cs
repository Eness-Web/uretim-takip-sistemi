namespace Mes.Domain.Authorization;

/// <summary>
/// Rol ile yetki arasındaki çoka-çok (many-to-many) bağlantı tablosu.
/// "Vardiya Amiri rolünde production.record yetkisi var" = bu tabloda bir satır.
///
/// RoleId sadece bir Guid: rolün kendisi Identity tablosunda (Infrastructure'da) duruyor.
/// Domain, Identity paketini tanımadığı için burada Role nesnesine navigation yok.
/// </summary>
public class RolePermission
{
    public Guid RoleId { get; set; }

    public int PermissionId { get; set; }

    public Permission Permission { get; set; } = null!;
}
