using Mes.Domain.Auditing;

namespace Mes.Application.Auditing;

/// <summary>Denetim kaydı için gereken bilgi. Details JSON'a çevrilir; şifre gibi alanlar ASLA konmaz.</summary>
public sealed record AuditEntry(
    AuditAction Action,
    string EntityType,
    string EntityId,
    Guid? UserId,
    string UserName,
    object? Details = null);

/// <summary>"Kim, ne zaman, neyi değiştirdi" kaydını yazar.</summary>
public interface IAuditLogger
{
    Task LogAsync(AuditEntry entry, CancellationToken ct = default);
}
