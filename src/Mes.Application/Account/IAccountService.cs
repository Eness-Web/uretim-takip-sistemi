using Mes.Application.Security;

namespace Mes.Application.Account;

public enum LoginResult
{
    Succeeded,
    InvalidCredentials,   // kullanıcı adı/şifre hatalı VEYA kullanıcı pasif (bilerek aynı mesaj)
    LockedOut,            // ekranda InvalidCredentials ile AYNI mesaj: hesabın var olduğu anlaşılmasın
    IpBlocked             // IP engelli; mesaj hesapla ilgili bilgi vermez
}

/// <summary>Giriş/çıkış işlemleri. Bileşenler (Login.razor) sadece bunu çağırır.</summary>
public interface IAccountService
{
    /// <param name="client">İstemci IP'si (sadece güvenilir proxy ayarından okunmuş hâli) ve tarayıcısı.</param>
    Task<LoginResult> LoginAsync(string userName, string password, ClientInfo client);

    /// <summary>Çerezi siler ve bu cihazdaki sunucu oturumunu kapatır.</summary>
    Task LogoutAsync();
}
