namespace Mes.Domain.Auditing;

/// <summary>
/// "Kim, ne zaman, neyi değiştirdi?" kaydı. Bu tabloya sadece eklenir;
/// kayıtlar asla güncellenmez veya silinmez.
/// </summary>
public class AuditLog
{
    public long Id { get; set; }

    /// <summary>Her zaman UTC. Ekranda gösterirken yerel saate çevrilir.</summary>
    public DateTime OccurredAtUtc { get; set; }

    /// <summary>İşlemi yapan kullanıcı. Sistemin kendi işlemlerinde (seed vb.) null olabilir.</summary>
    public Guid? UserId { get; set; }

    /// <summary>
    /// İşlem anındaki kullanıcı adının kopyası. Kullanıcı sonradan pasife alınsa
    /// veya adı değişse bile log, o gün kimin yaptığını göstermeye devam eder.
    /// </summary>
    public string UserName { get; set; } = string.Empty;

    public AuditAction Action { get; set; }

    /// <summary>Değişen kaydın türü (ör. "User", "Role").</summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>Değişen kaydın kimliği, metin olarak (Guid de olabilir, sayı da).</summary>
    public string EntityId { get; set; } = string.Empty;

    /// <summary>Değişiklik detayı, JSON olarak (eski/yeni değerler). Şifre gibi alanlar ASLA yazılmaz.</summary>
    public string? Details { get; set; }
}
