using Mes.Application.Authorization;
using Mes.Application.Security;
using Mes.Domain.Authorization;
using Mes.Domain.Security;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Security;

internal sealed class UserSessionService : IUserSessionService
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly IPermissionService _permissions;
    private readonly TimeProvider _time;
    private readonly SecurityOptions _options;

    public UserSessionService(
        IDbContextFactory<MesDbContext> dbFactory,
        IPermissionService permissions,
        TimeProvider time,
        IOptions<SecurityOptions> options)
    {
        _dbFactory = dbFactory;
        _permissions = permissions;
        _time = time;
        _options = options.Value;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    private TimeSpan IdleTimeout => TimeSpan.FromMinutes(_options.SessionIdleMinutes);

    private TimeSpan AbandonAfter => TimeSpan.FromHours(_options.SessionAbandonHours);

    public async Task<Guid> StartAsync(Guid userId, ClientInfo client)
    {
        var now = Now;
        var session = new UserSession
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAtUtc = now,
            LastActivityAtUtc = now,
            LastSeenAtUtc = now,
            IpAddress = IpAddressNormalizer.Normalize(client.IpAddress),
            UserAgent = Truncate(client.UserAgent, 256),
            // Muafiyet girişte belirlenir; yetki sonradan alınırsa bir sonraki girişte geçerli olur
            // (gerekirse yönetici oturumu hemen sonlandırabilir).
            IdleTimeoutExempt = await _permissions.HasPermissionAsync(userId, PermissionKeys.SessionNoIdleTimeout)
        };

        await using var db = await _dbFactory.CreateDbContextAsync();
        db.UserSessions.Add(session);
        await db.SaveChangesAsync();
        return session.Id;
    }

    public async Task<bool> ValidateAsync(Guid sessionId, Guid userId, bool recordActivity)
    {
        var now = Now;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var session = await db.UserSessions.FirstOrDefaultAsync(s => s.Id == sessionId);

        // Başka kullanıcının oturum numarası kullanılamaz.
        if (session is null || session.UserId != userId || session.EndedAtUtc is not null)
        {
            return false;
        }

        if (session.EndExpiredReason(now, IdleTimeout, AbandonAfter) is { } reason)
        {
            session.EndedAtUtc = now;
            session.EndReason = reason;
            session.EndedBy = LoginThrottle.SystemActor;
            await db.SaveChangesAsync();
            return false;
        }

        // Her istekte veritabanına yazmamak için en fazla SessionActivityWriteSeconds'ta bir yazılır.
        var writeEvery = TimeSpan.FromSeconds(_options.SessionActivityWriteSeconds);
        var changed = false;
        if (now - session.LastSeenAtUtc >= writeEvery)
        {
            session.LastSeenAtUtc = now;
            changed = true;
        }

        if (recordActivity && now - session.LastActivityAtUtc >= writeEvery)
        {
            session.LastActivityAtUtc = now;
            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync();
        }

        return true;
    }

    public async Task EndAsync(Guid sessionId, SessionEndReason reason, string? endedBy = null)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EndWhereAsync(db, db.UserSessions.Where(s => s.Id == sessionId), reason, endedBy);
    }

    public async Task EndAllForUserAsync(Guid userId, SessionEndReason reason, string? endedBy = null)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EndWhereAsync(db, db.UserSessions.Where(s => s.UserId == userId), reason, endedBy);
    }

    private async Task EndWhereAsync(MesDbContext db, IQueryable<UserSession> query, SessionEndReason reason, string? endedBy)
    {
        var now = Now;
        var open = await query.Where(s => s.EndedAtUtc == null).ToListAsync();
        foreach (var session in open)
        {
            session.EndedAtUtc = now;
            session.EndReason = reason;
            session.EndedBy = endedBy;
        }

        await db.SaveChangesAsync();
    }

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
