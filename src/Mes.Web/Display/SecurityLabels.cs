using Mes.Domain.Security;

namespace Mes.Web.Display;

/// <summary>Güvenlik sayfasındaki enum değerlerinin Türkçe karşılıkları.</summary>
public static class SecurityLabels
{
    public static string Failure(LoginFailureReason? reason) => reason switch
    {
        null => "Başarılı",
        LoginFailureReason.UnknownUser => "Kullanıcı yok",
        LoginFailureReason.WrongPassword => "Hatalı şifre",
        LoginFailureReason.InactiveUser => "Pasif kullanıcı",
        LoginFailureReason.LockedOut => "Hesap kilitli",
        LoginFailureReason.IpBlocked => "IP engelli",
        _ => reason.ToString()!
    };

    public static string Event(SecurityEventType type) => type switch
    {
        SecurityEventType.AccountLocked => "Hesap kilitlendi",
        SecurityEventType.AccountUnlocked => "Hesap kilidi açıldı",
        SecurityEventType.IpBlockedAutomatically => "IP otomatik engellendi",
        SecurityEventType.IpBlockedManually => "IP kalıcı engellendi",
        SecurityEventType.IpUnblocked => "IP engeli kaldırıldı",
        SecurityEventType.SessionRevoked => "Oturum sonlandırıldı",
        _ => type.ToString()
    };

    public static string EventBadge(SecurityEventType type) => type switch
    {
        SecurityEventType.AccountUnlocked or SecurityEventType.IpUnblocked => "badge-muted",
        _ => "badge-warn"
    };
}
