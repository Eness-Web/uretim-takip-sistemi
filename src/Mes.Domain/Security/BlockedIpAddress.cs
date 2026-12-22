namespace Mes.Domain.Security;

/// <summary>
/// Bir IP engeli. Geçici engel (ExpiresAtUtc dolu) sistem tarafından otomatik konur;
/// kalıcı engel (ExpiresAtUtc boş) sadece yönetici tarafından konur ve kaldırılır.
/// Engel silinmez: kaldırılınca UnblockedAtUtc doldurulur, geçmiş korunur.
/// </summary>
public class BlockedIpAddress
{
    public int Id { get; set; }

    public string IpAddress { get; set; } = string.Empty;

    public DateTime BlockedAtUtc { get; set; }

    /// <summary>Boşsa kalıcı engel.</summary>
    public DateTime? ExpiresAtUtc { get; set; }

    public string Reason { get; set; } = string.Empty;

    /// <summary>Engeli koyan (otomatik engelde "Sistem").</summary>
    public string BlockedBy { get; set; } = string.Empty;

    public DateTime? UnblockedAtUtc { get; set; }

    public string? UnblockedBy { get; set; }

    public bool IsPermanent => ExpiresAtUtc is null;

    public bool IsActiveAt(DateTime utcNow) =>
        UnblockedAtUtc is null && (ExpiresAtUtc is null || ExpiresAtUtc > utcNow);
}
