using Microsoft.AspNetCore.Identity;

namespace Mes.Infrastructure.Identity;

/// <summary>
/// Rol: yetkilerin isimli bir paketi ("Vardiya Amiri" gibi).
/// Roller yönetici panelinden oluşturulur; kodda hiçbir rol adı geçmez.
/// </summary>
public class AppRole : IdentityRole<Guid>
{
    public string? Description { get; set; }
}
