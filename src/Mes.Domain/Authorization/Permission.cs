namespace Mes.Domain.Authorization;

/// <summary>
/// Permissions tablosundaki bir satır: tek bir yetki.
/// Key, PermissionKeys içindeki sabitlerden biridir (ör. "users.manage").
/// Name/Description yönetici panelinde insanların okuyacağı Türkçe metindir.
/// </summary>
public class Permission
{
    public int Id { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Panelde yetkileri gruplamak için (ör. "Kullanıcılar", "Üretim").</summary>
    public string Group { get; set; } = string.Empty;

    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}
