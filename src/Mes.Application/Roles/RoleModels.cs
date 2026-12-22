using System.ComponentModel.DataAnnotations;

namespace Mes.Application.Roles;

public sealed record RoleListItem(Guid Id, string Name, string? Description, int UserCount, int PermissionCount);

/// <summary>Veritabanındaki bir yetki: ekranda gruplu checkbox listesi olarak gösterilir.</summary>
public sealed record PermissionItem(string Key, string Name, string Group, string? Description);

public sealed class RoleEditModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Rol adı gerekli.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Rol adı 2-50 karakter olmalı.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(250, ErrorMessage = "Açıklama en fazla 250 karakter olabilir.")]
    public string? Description { get; set; }

    public HashSet<string> PermissionKeys { get; set; } = [];
}
