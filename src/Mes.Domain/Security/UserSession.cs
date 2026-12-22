namespace Mes.Domain.Security;

/// <summary>
/// Bir cihazdaki tek bir oturum. Girişte açılır; numarası (Id) cookie'ye yazılır.
/// Her istekte bu kayıt kontrol edilir: bitmişse ya da süresi dolmuşsa cookie geçersizdir.
/// Kayıtlar silinmez, geçmiş için durur.
/// </summary>
public class UserSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Kullanıcının son gerçek etkileşimi (tıklama, tuş, sayfa geçişi). Otomatik yenilemeler sayılmaz.</summary>
    public DateTime LastActivityAtUtc { get; set; }

    /// <summary>
    /// Bu oturumdan son istek (açık sayfanın dakikalık kontrolü dahil). Sayfa/tarayıcı kapanınca durur;
    /// uzun süre görülmeyen oturum terk edilmiş sayılır (süre sınırı olmayanlar dahil).
    /// </summary>
    public DateTime LastSeenAtUtc { get; set; }

    public string IpAddress { get; set; } = string.Empty;

    /// <summary>Tarayıcı bilgisi (User-Agent), cihazı ayırt etmek için.</summary>
    public string? UserAgent { get; set; }

    /// <summary>Girişte kullanıcının "süre sınırı yok" yetkisi vardıysa true; hareketsizlikte kapanmaz.</summary>
    public bool IdleTimeoutExempt { get; set; }

    public DateTime? EndedAtUtc { get; set; }

    public SessionEndReason? EndReason { get; set; }

    /// <summary>Oturumu kim kapattı (yönetici / sistem). Kullanıcının kendi çıkışında boş.</summary>
    public string? EndedBy { get; set; }

    /// <summary>Süresi dolduysa nedeni; dolmadıysa null.</summary>
    public SessionEndReason? EndExpiredReason(DateTime utcNow, TimeSpan idleTimeout, TimeSpan abandonAfter)
    {
        if (utcNow - LastSeenAtUtc > abandonAfter) return SessionEndReason.Abandoned;
        if (!IdleTimeoutExempt && utcNow - LastActivityAtUtc > idleTimeout) return SessionEndReason.IdleTimeout;
        return null;
    }
}

public enum SessionEndReason
{
    Logout,
    IdleTimeout,
    Abandoned,
    RevokedByAdmin,
    UserDeactivated
}
