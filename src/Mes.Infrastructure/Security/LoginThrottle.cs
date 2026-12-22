using Mes.Domain.Security;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Security;

/// <summary>
/// Giriş denemelerini kaydeder ve IP bazlı brute force korumasını uygular.
/// Hesap kilidi Identity'de (5 deneme / 10 dk); bu sınıf IP tarafından sorumlu.
/// Sadece AccountService kullandığı için ayrı bir interface'i yok.
/// </summary>
internal sealed class LoginThrottle
{
    public const string SystemActor = "Sistem";

    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly TimeProvider _time;
    private readonly SecurityOptions _options;

    public LoginThrottle(IDbContextFactory<MesDbContext> dbFactory, TimeProvider time, IOptions<SecurityOptions> options)
    {
        _dbFactory = dbFactory;
        _time = time;
        _options = options.Value;
    }

    public async Task<bool> IsBlockedAsync(string ipAddress)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.BlockedIpAddresses.AnyAsync(b =>
            b.IpAddress == ipAddress && b.UnblockedAtUtc == null && (b.ExpiresAtUtc == null || b.ExpiresAtUtc > now));
    }

    /// <summary>Denemeyi kaydeder; başarısızsa IP eşiğini kontrol edip gerekirse IP'yi geçici engeller.</summary>
    /// <returns>Bu deneme yüzünden IP yeni engellendiyse true.</returns>
    public async Task<bool> RecordAsync(string email, Guid? userId, string ipAddress, LoginFailureReason? failure)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        await using var db = await _dbFactory.CreateDbContextAsync();

        db.LoginAttempts.Add(new LoginAttempt
        {
            AttemptedAtUtc = now,
            Email = Truncate(email, 256),
            UserId = userId,
            IpAddress = ipAddress,
            Succeeded = failure is null,
            FailureReason = failure
        });
        await db.SaveChangesAsync();

        // Engelli IP'nin reddedilen istekleri eşiğe sayılmaz (engel zaten var).
        if (failure is null or LoginFailureReason.IpBlocked)
        {
            return false;
        }

        // Pencere başı: son N dakika; ama bu IP'nin son engeli daha yeniyse ondan sonrası sayılır.
        // Böylece süresi biten ya da yöneticinin kaldırdığı engelden sonra eski denemeler tekrar engel koydurmaz.
        var since = now.AddMinutes(-_options.IpFailureWindowMinutes);
        var lastBlock = await db.BlockedIpAddresses.Where(b => b.IpAddress == ipAddress)
            .MaxAsync(b => (DateTime?)(b.UnblockedAtUtc ?? b.BlockedAtUtc));
        if (lastBlock > since) since = lastBlock.Value;

        var failures = await db.LoginAttempts.CountAsync(a =>
            a.IpAddress == ipAddress && !a.Succeeded && a.FailureReason != LoginFailureReason.IpBlocked && a.AttemptedAtUtc > since);

        if (failures < _options.IpFailureThreshold)
        {
            return false;
        }

        db.BlockedIpAddresses.Add(new BlockedIpAddress
        {
            IpAddress = ipAddress,
            BlockedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(_options.IpBlockMinutes),
            Reason = $"{_options.IpFailureWindowMinutes} dakikada {failures} başarısız giriş",
            BlockedBy = SystemActor
        });
        db.SecurityEvents.Add(new SecurityEvent
        {
            OccurredAtUtc = now,
            Type = SecurityEventType.IpBlockedAutomatically,
            IpAddress = ipAddress,
            Email = Truncate(email, 256),
            Details = $"{_options.IpBlockMinutes} dakika geçici engel ({failures} başarısız giriş)"
        });
        await db.SaveChangesAsync();
        return true;
    }

    public async Task LogEventAsync(SecurityEventType type, string? ipAddress, string? email, Guid? userId, string? details)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        db.SecurityEvents.Add(new SecurityEvent
        {
            OccurredAtUtc = _time.GetUtcNow().UtcDateTime,
            Type = type,
            IpAddress = ipAddress,
            Email = email is null ? null : Truncate(email, 256),
            UserId = userId,
            Details = details is null ? null : Truncate(details, 500)
        });
        await db.SaveChangesAsync();
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
