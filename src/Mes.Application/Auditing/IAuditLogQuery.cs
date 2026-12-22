using Mes.Domain.Auditing;

namespace Mes.Application.Auditing;

public sealed class AuditLogFilter
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public AuditAction? Action { get; set; }

    /// <summary>İşlemi yapan kişi veya etkilenen kaydın adında arar.</summary>
    public string? Search { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}

/// <param name="TargetName">Etkilenen kaydın okunur adı (kullanıcı adı, rol adı); bulunamazsa Id.</param>
public sealed record AuditLogItem(
    long Id,
    DateTime OccurredAtUtc,
    string UserName,
    AuditAction Action,
    string EntityType,
    string TargetName,
    string? Details);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int PageCount => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}

/// <summary>
/// Denetim kaydını okumak için. Yazan taraf (IAuditLogger) ayrı tutuldu:
/// log yazan her servisin okuma yetkisine ihtiyacı yok (Interface Segregation).
/// </summary>
public interface IAuditLogQuery
{
    Task<PagedResult<AuditLogItem>> SearchAsync(AuditLogFilter filter);
}
