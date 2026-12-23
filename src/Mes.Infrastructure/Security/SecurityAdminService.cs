using Mes.Application.Auditing;
using Mes.Application.Common;
using Mes.Application.Security;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Security;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Security;

internal sealed class SecurityAdminService : ISecurityAdminService
{
    private const int MaxTake = 500;

    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly IAuditLogger _audit;
    private readonly TimeProvider _time;
    private readonly SecurityOptions _options;

    public SecurityAdminService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, IAuditLogger audit, TimeProvider time,
        IOptions<SecurityOptions> options)
    {
        _options = options.Value;
        _dbFactory = dbFactory;
        _guard = guard;
        _audit = audit;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<BlockedIpItem>> GetActiveBlocksAsync()
    {
        await _guard.RequireAsync(PermissionKeys.SecurityView);
        var now = Now;
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.BlockedIpAddresses.AsNoTracking()
            .Where(b => b.UnblockedAtUtc == null && (b.ExpiresAtUtc == null || b.ExpiresAtUtc > now))
            .OrderByDescending(b => b.BlockedAtUtc)
            .Select(b => new BlockedIpItem(b.Id, b.IpAddress, b.BlockedAtUtc, b.ExpiresAtUtc, b.Reason, b.BlockedBy))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<LockedAccountItem>> GetLockedAccountsAsync()
    {
        await _guard.RequireAsync(PermissionKeys.SecurityView);
        var now = _time.GetUtcNow();
        await using var db = await _dbFactory.CreateDbContextAsync();
        // LockoutEnd bir DateTimeOffset; SQLite bunu SQL'de karşılaştıramıyor (MySQL çeviriyor).
        // Null olmayanları çekip "hâlâ kilitli mi?" karşılaştırmasını bellekte yapıyoruz (kilitli hesap sayısı zaten çok az).
        var users = await db.Users.AsNoTracking()
            .Where(u => u.LockoutEnd != null)
            .Select(u => new { u.Id, u.FullName, u.UserName, u.LockoutEnd })
            .ToListAsync();
        return users.Where(u => u.LockoutEnd > now)
            .OrderBy(u => u.LockoutEnd)
            .Select(u => new LockedAccountItem(u.Id, u.FullName, u.UserName ?? "", u.LockoutEnd!.Value.UtcDateTime))
            .ToList();
    }

    public async Task<IReadOnlyList<LoginAttemptItem>> GetLoginAttemptsAsync(bool failedOnly, int take = 100)
    {
        await _guard.RequireAsync(PermissionKeys.SecurityView);
        take = Math.Clamp(take, 1, MaxTake);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.LoginAttempts.AsNoTracking()
            .Where(a => !failedOnly || !a.Succeeded)
            .OrderByDescending(a => a.Id)
            .Take(take)
            .Select(a => new LoginAttemptItem(a.Id, a.AttemptedAtUtc, a.Email, a.IpAddress, a.Succeeded, a.FailureReason))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<SecurityEventItem>> GetSecurityEventsAsync(int take = 100)
    {
        await _guard.RequireAsync(PermissionKeys.SecurityView);
        take = Math.Clamp(take, 1, MaxTake);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.SecurityEvents.AsNoTracking()
            .OrderByDescending(e => e.Id)
            .Take(take)
            .Select(e => new SecurityEventItem(e.Id, e.OccurredAtUtc, e.Type, e.IpAddress, e.Email, e.Details))
            .ToListAsync();
    }

    public async Task<OperationResult> BlockIpAsync(string ipAddress, string reason)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.SecurityManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (!IpAddressNormalizer.TryNormalize(ipAddress, out var ip)) return OperationResult.Fail("Geçerli bir IP adresi girin.");
        reason = reason?.Trim() ?? "";
        if (reason.Length == 0) return OperationResult.Fail("Engel nedeni zorunlu.");
        if (reason.Length > 200) return OperationResult.Fail("Engel nedeni en fazla 200 karakter olabilir.");

        var now = Now;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (await db.BlockedIpAddresses.AnyAsync(b => b.IpAddress == ip && b.UnblockedAtUtc == null && b.ExpiresAtUtc == null))
        {
            return OperationResult.Fail($"{ip} zaten kalıcı olarak engelli.");
        }

        var block = new BlockedIpAddress { IpAddress = ip, BlockedAtUtc = now, Reason = reason, BlockedBy = actor.UserName };
        db.BlockedIpAddresses.Add(block);
        db.SecurityEvents.Add(new SecurityEvent
        {
            OccurredAtUtc = now, Type = SecurityEventType.IpBlockedManually, IpAddress = ip, UserId = actor.UserId,
            Details = $"Kalıcı engel ({actor.UserName}): {reason}"
        });
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(AuditAction.IpBlocked, "IpAddress", ip, actor.UserId, actor.UserName,
            new { Permanent = true, Reason = reason }));
        return OperationResult.Ok();
    }

    public async Task<OperationResult> UnblockIpAsync(int blockId)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.SecurityManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        var now = Now;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var block = await db.BlockedIpAddresses.FirstOrDefaultAsync(b => b.Id == blockId);
        if (block is null || !block.IsActiveAt(now)) return OperationResult.Fail("Engel bulunamadı veya zaten kalkmış.");

        block.UnblockedAtUtc = now;
        block.UnblockedBy = actor.UserName;
        db.SecurityEvents.Add(new SecurityEvent
        {
            OccurredAtUtc = now, Type = SecurityEventType.IpUnblocked, IpAddress = block.IpAddress, UserId = actor.UserId,
            Details = $"Engel kaldırıldı ({actor.UserName})"
        });
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(AuditAction.IpUnblocked, "IpAddress", block.IpAddress, actor.UserId, actor.UserName,
            new { WasPermanent = block.IsPermanent, block.Reason }));
        return OperationResult.Ok();
    }

    public async Task<OperationResult> UnlockAccountAsync(Guid userId)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.SecurityManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return OperationResult.Fail("Kullanıcı bulunamadı.");
        if (user.LockoutEnd is null || user.LockoutEnd <= _time.GetUtcNow()) return OperationResult.Fail("Hesap zaten kilitli değil.");

        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        user.ConcurrencyStamp = Guid.NewGuid().ToString(); // UserManager'ın yaptığı gibi: eşzamanlı düzenleme algılansın
        db.SecurityEvents.Add(new SecurityEvent
        {
            OccurredAtUtc = Now, Type = SecurityEventType.AccountUnlocked, Email = user.UserName, UserId = user.Id,
            Details = $"Kilit açıldı ({actor.UserName})"
        });
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(AuditAction.AccountUnlocked, "User", user.Id.ToString(), actor.UserId, actor.UserName));
        return OperationResult.Ok();
    }

    public async Task<IReadOnlyList<ActiveSessionItem>> GetActiveSessionsAsync()
    {
        await _guard.RequireAsync(PermissionKeys.SecurityView);
        // UserSession.EndExpiredReason ile aynı kural, veritabanında çalışsın diye sorgu olarak.
        var idleSince = Now.AddMinutes(-_options.SessionIdleMinutes);
        var seenSince = Now.AddHours(-_options.SessionAbandonHours);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.UserSessions.AsNoTracking()
            .Where(s => s.EndedAtUtc == null && s.LastSeenAtUtc >= seenSince &&
                        (s.IdleTimeoutExempt || s.LastActivityAtUtc >= idleSince))
            .Join(db.Users, s => s.UserId, u => u.Id, (s, u) => new { s, u.FullName, u.UserName })
            .OrderByDescending(x => x.s.LastActivityAtUtc)
            .Take(MaxTake)
            .Select(x => new ActiveSessionItem(x.s.Id, x.s.UserId, x.FullName, x.UserName ?? "", x.s.CreatedAtUtc,
                x.s.LastActivityAtUtc, x.s.IpAddress, x.s.UserAgent, x.s.IdleTimeoutExempt))
            .ToListAsync();
    }

    public async Task<OperationResult> EndSessionAsync(Guid sessionId)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.SecurityManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        var now = Now;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var session = await db.UserSessions.FirstOrDefaultAsync(s => s.Id == sessionId);
        if (session is null || session.EndedAtUtc is not null) return OperationResult.Fail("Oturum bulunamadı veya zaten kapalı.");

        var userName = await db.Users.Where(u => u.Id == session.UserId).Select(u => u.UserName).FirstOrDefaultAsync();
        session.EndedAtUtc = now;
        session.EndReason = SessionEndReason.RevokedByAdmin;
        session.EndedBy = actor.UserName;
        db.SecurityEvents.Add(new SecurityEvent
        {
            OccurredAtUtc = now, Type = SecurityEventType.SessionRevoked, IpAddress = session.IpAddress, Email = userName,
            UserId = session.UserId, Details = $"Oturum sonlandırıldı ({actor.UserName})"
        });
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(AuditAction.SessionEnded, "UserSession", session.Id.ToString(), actor.UserId, actor.UserName,
            new { session.UserId, UserName = userName, session.IpAddress }));
        return OperationResult.Ok();
    }
}