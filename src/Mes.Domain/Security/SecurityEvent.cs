namespace Mes.Domain.Security;

/// <summary>
/// Güvenlik açısından önemli olaylar (hesap kilitlendi, IP engellendi...). Yöneticinin
/// "Güvenlik olayları" listesi buradan okunur. Kayıt sadece eklenir, güncellenmez/silinmez.
/// </summary>
public class SecurityEvent
{
    public long Id { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public SecurityEventType Type { get; set; }

    public string? IpAddress { get; set; }

    /// <summary>Girişte yazılan ad (kullanıcı adı; 2026-12-22 öncesi kayıtlarda e-posta).</summary>
    public string? Email { get; set; }

    public Guid? UserId { get; set; }

    /// <summary>Kısa açıklama. Şifre gibi gizli bilgi ASLA yazılmaz.</summary>
    public string? Details { get; set; }
}

public enum SecurityEventType
{
    AccountLocked,
    AccountUnlocked,
    IpBlockedAutomatically,
    IpBlockedManually,
    IpUnblocked,
    SessionRevoked
}
