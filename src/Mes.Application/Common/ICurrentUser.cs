namespace Mes.Application.Common;

/// <param name="UserName">Giriş adı (e-posta); audit kayıtlarında kullanılır.</param>
/// <param name="FullName">Ekranlarda ve üretim kayıtlarında görünen ad soyad.</param>
public sealed record CurrentUserInfo(Guid? UserId, string UserName, string? FullName = null)
{
    public bool IsAuthenticated => UserId is not null;

    public string DisplayName => string.IsNullOrWhiteSpace(FullName) ? UserName : FullName;
}

/// <summary>
/// İşlemi yapan kullanıcı kim? Servisler (audit, yetki kontrolü) bunu sorar.
/// Web katmanı uygular; Blazor'da HttpContext her zaman olmadığı için oturum durumundan okur.
/// </summary>
public interface ICurrentUser
{
    Task<CurrentUserInfo> GetAsync();
}
