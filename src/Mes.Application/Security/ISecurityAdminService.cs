using Mes.Application.Common;
using Mes.Domain.Security;

namespace Mes.Application.Security;

public sealed record BlockedIpItem(
    int Id, string IpAddress, DateTime BlockedAtUtc, DateTime? ExpiresAtUtc, string Reason, string BlockedBy)
{
    public bool IsPermanent => ExpiresAtUtc is null;
}

public sealed record LockedAccountItem(Guid UserId, string FullName, string UserName, DateTime LockedUntilUtc);

public sealed record LoginAttemptItem(
    long Id, DateTime AttemptedAtUtc, string UserName, string IpAddress, bool Succeeded, LoginFailureReason? FailureReason);

public sealed record ActiveSessionItem(
    Guid Id, Guid UserId, string FullName, string UserName, DateTime CreatedAtUtc, DateTime LastActivityAtUtc,
    string IpAddress, string? UserAgent, bool IdleTimeoutExempt);

public sealed record SecurityEventItem(
    long Id, DateTime OccurredAtUtc, SecurityEventType Type, string? IpAddress, string? UserName, string? Details);

/// <summary>
/// Yöneticinin Güvenlik sayfası: IP engelleri, kilitli hesaplar, giriş denemeleri, güvenlik olayları.
/// Okuma security.view, değiştirme security.manage ister; kontrol sunucuda yapılır.
/// </summary>
public interface ISecurityAdminService
{
    Task<IReadOnlyList<BlockedIpItem>> GetActiveBlocksAsync();

    Task<IReadOnlyList<LockedAccountItem>> GetLockedAccountsAsync();

    Task<IReadOnlyList<LoginAttemptItem>> GetLoginAttemptsAsync(bool failedOnly, int take = 100);

    Task<IReadOnlyList<SecurityEventItem>> GetSecurityEventsAsync(int take = 100);

    /// <summary>IP'yi kalıcı engeller (sadece yönetici kaldırabilir).</summary>
    Task<OperationResult> BlockIpAsync(string ipAddress, string reason);

    Task<OperationResult> UnblockIpAsync(int blockId);

    Task<OperationResult> UnlockAccountAsync(Guid userId);

    /// <summary>Şu an açık oturumlar (bitmemiş ve hareketsizlik süresi dolmamış).</summary>
    Task<IReadOnlyList<ActiveSessionItem>> GetActiveSessionsAsync();

    /// <summary>Oturumu sunucuda kapatır; o cihazdaki açık sayfa en geç 1 dakikada giriş ekranına döner.</summary>
    Task<OperationResult> EndSessionAsync(Guid sessionId);
}
