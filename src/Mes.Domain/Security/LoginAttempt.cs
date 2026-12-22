namespace Mes.Domain.Security;

/// <summary>
/// Her giriş denemesinin kaydı (başarılı ve başarısız). IP bazlı brute force tespiti ve
/// yöneticinin "son girişler / başarısız girişler" listesi buradan okunur. Kayıt sadece eklenir.
/// </summary>
public class LoginAttempt
{
    public long Id { get; set; }

    public DateTime AttemptedAtUtc { get; set; }

    /// <summary>Girişte yazılan ad (kullanıcı olmasa bile, saldırı izini görmek için). 2026-12-22 öncesi kayıtlarda e-postadır.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Yazılan ad bir kullanıcıya aitse onun kimliği.</summary>
    public Guid? UserId { get; set; }

    public string IpAddress { get; set; } = string.Empty;

    public bool Succeeded { get; set; }

    public LoginFailureReason? FailureReason { get; set; }
}

public enum LoginFailureReason
{
    UnknownUser,
    WrongPassword,
    InactiveUser,
    LockedOut,

    /// <summary>İstek, IP engelli olduğu için şifreye bakılmadan reddedildi. IP eşiğinde sayılmaz.</summary>
    IpBlocked
}
