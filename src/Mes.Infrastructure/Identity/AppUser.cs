using Microsoft.AspNetCore.Identity;

namespace Mes.Infrastructure.Identity;

/// <summary>
/// Sistemdeki kullanıcı. IdentityUser'dan miras alır; şifre hash'i, e-posta,
/// lockout sayaçları gibi alanlar oradan gelir. Biz sadece kendi ihtiyacımızı ekliyoruz.
/// Guid anahtar: tahmin edilemez ve farklı ortamlar arasında çakışmaz.
/// </summary>
public class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// Kullanıcı asla silinmez; işten ayrılınca false yapılır.
    /// false ise giriş yapamaz (bunu bir sonraki adımda SignInManager'a bağlayacağız).
    /// </summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; }
}
