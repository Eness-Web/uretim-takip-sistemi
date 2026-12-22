using System.ComponentModel.DataAnnotations;

namespace Mes.Web.Components.Account;

/// <summary>Giriş formunun verisi. Attribute'lar sunucu tarafında doğrulanır (model validation).</summary>
public sealed class LoginModel
{
    [Required(ErrorMessage = "E-posta gerekli.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre gerekli.")]
    [StringLength(128)]
    public string Password { get; set; } = string.Empty;
}
