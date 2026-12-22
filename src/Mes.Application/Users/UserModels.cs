using System.ComponentModel.DataAnnotations;

namespace Mes.Application.Users;

// DTO (Data Transfer Object): ekran ile servis arasında taşınan sade veri.
// Entity'yi (AppUser) doğrudan ekrana vermiyoruz: şifre hash'i gibi alanlar dışarı sızmasın.

public sealed record UserListItem(
    Guid Id,
    string FullName,
    string Email,
    bool IsActive,
    bool IsLockedOut,
    IReadOnlyList<string> Roles,
    DateTime CreatedAtUtc);

public sealed record RoleOption(Guid Id, string Name);

public sealed class UserEditModel
{
    /// <summary>Düzenlemede kullanıcının Id'si; yeni kullanıcıda oluşturulduktan sonra servis doldurur.</summary>
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Ad soyad gerekli.")]
    [StringLength(100, ErrorMessage = "Ad soyad en fazla 100 karakter olabilir.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta gerekli.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    /// <summary>Sadece yeni kullanıcıda kullanılır; düzenlemede şifre ayrı "sıfırla" işlemiyle değişir.</summary>
    [StringLength(128)]
    public string? Password { get; set; }

    public List<Guid> RoleIds { get; set; } = [];
}
