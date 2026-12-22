using Mes.Application.Security;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Security;
using Mes.Infrastructure.Auditing;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Identity;
using Mes.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mes.Tests.Infrastructure;

public class SessionTests
{
    private static readonly ClientInfo Client = new("203.0.113.10", "Mozilla/5.0 (Windows NT 10.0) Chrome/120.0");

    private readonly TestDbFactory _db = new();
    private readonly FakeTime _time = new(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));
    private readonly FakePermissions _userPermissions = new() { AllowAll = false }; // "süre sınırı yok" yetkisi yok
    private readonly FakePermissions _adminPermissions = new();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _adminId = Guid.NewGuid();

    public SessionTests()
    {
        using var db = _db.CreateDbContext();
        db.Users.Add(new AppUser { Id = _userId, UserName = "op@example.com", Email = "op@example.com", FullName = "Test Operatör" });
        db.SaveChanges();
    }

    private static IOptions<SecurityOptions> Options30 => Options.Create(new SecurityOptions
    {
        SessionIdleMinutes = 30, SessionActivityWriteSeconds = 60
    });

    private UserSessionService Sessions() => new(_db, _userPermissions, _time, Options30);

    private SecurityAdminService Admin() => new(_db,
        new PermissionGuard(_adminPermissions, new FakeCurrentUser(_adminId)), new AuditLogger(_db, _time), _time, Options30);

    [Fact]
    public async Task New_session_is_valid_and_stores_device_info()
    {
        var id = await Sessions().StartAsync(_userId, Client);

        Assert.True(await Sessions().ValidateAsync(id, _userId, recordActivity: true));
        await using var db = _db.CreateDbContext();
        var s = await db.UserSessions.SingleAsync();
        Assert.Equal("203.0.113.10", s.IpAddress);
        Assert.Contains("Chrome", s.UserAgent);
        Assert.False(s.IdleTimeoutExempt);
    }

    [Fact]
    public async Task Session_of_another_user_is_rejected()
    {
        var id = await Sessions().StartAsync(_userId, Client);

        Assert.False(await Sessions().ValidateAsync(id, Guid.NewGuid(), recordActivity: true));
        Assert.False(await Sessions().ValidateAsync(Guid.NewGuid(), _userId, recordActivity: true));
    }

    [Fact]
    public async Task Idle_session_expires_after_30_minutes_and_stays_closed()
    {
        var id = await Sessions().StartAsync(_userId, Client);

        _time.Advance(TimeSpan.FromMinutes(31));
        Assert.False(await Sessions().ValidateAsync(id, _userId, recordActivity: true));

        await using var db = _db.CreateDbContext();
        Assert.Equal(SessionEndReason.IdleTimeout, (await db.UserSessions.SingleAsync()).EndReason);
    }

    [Fact]
    public async Task Activity_keeps_session_alive_but_background_checks_do_not()
    {
        var id = await Sessions().StartAsync(_userId, Client);

        // Kullanıcı 20. dakikada tıklıyor: süre oradan yeniden başlar.
        _time.Advance(TimeSpan.FromMinutes(20));
        Assert.True(await Sessions().ValidateAsync(id, _userId, recordActivity: true));

        // Sonraki 25 dk sadece arka plan kontrolü (açık sayfa): aktivite sayılmaz.
        _time.Advance(TimeSpan.FromMinutes(25));
        Assert.True(await Sessions().ValidateAsync(id, _userId, recordActivity: false));

        _time.Advance(TimeSpan.FromMinutes(6)); // son tıklamadan 31 dk sonra
        Assert.False(await Sessions().ValidateAsync(id, _userId, recordActivity: false));
    }

    [Fact]
    public async Task User_with_no_idle_timeout_permission_stays_signed_in_while_page_is_open()
    {
        _userPermissions.AllowAll = true;
        var id = await Sessions().StartAsync(_userId, Client);

        // 12 saat boyunca hiç tıklama yok; açık sayfa sadece arka planda kontrol ediyor.
        for (var i = 0; i < 12 * 60; i++)
        {
            _time.Advance(TimeSpan.FromMinutes(1));
            Assert.True(await Sessions().ValidateAsync(id, _userId, recordActivity: false));
        }
    }

    [Fact]
    public async Task Session_not_seen_for_8_hours_is_abandoned_even_without_time_limit()
    {
        // Tarayıcı kapandı (cookie gitti): sayfa artık kontrol etmiyor.
        _userPermissions.AllowAll = true;
        var id = await Sessions().StartAsync(_userId, Client);

        _time.Advance(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(1));

        Assert.Empty(await Admin().GetActiveSessionsAsync());
        Assert.False(await Sessions().ValidateAsync(id, _userId, recordActivity: true));
        await using var db = _db.CreateDbContext();
        Assert.Equal(SessionEndReason.Abandoned, (await db.UserSessions.SingleAsync()).EndReason);
    }

    [Fact]
    public async Task Ended_session_is_rejected()
    {
        var id = await Sessions().StartAsync(_userId, Client);

        await Sessions().EndAsync(id, SessionEndReason.Logout);

        Assert.False(await Sessions().ValidateAsync(id, _userId, recordActivity: true));
    }

    [Fact]
    public async Task End_all_closes_every_device_of_user()
    {
        var pc = await Sessions().StartAsync(_userId, Client);
        var phone = await Sessions().StartAsync(_userId, new ClientInfo("198.51.100.4", "Android"));

        await Sessions().EndAllForUserAsync(_userId, SessionEndReason.UserDeactivated, "yonetici");

        Assert.False(await Sessions().ValidateAsync(pc, _userId, recordActivity: true));
        Assert.False(await Sessions().ValidateAsync(phone, _userId, recordActivity: true));
    }

    [Fact]
    public async Task Admin_lists_active_sessions_and_can_end_one()
    {
        var keep = await Sessions().StartAsync(_userId, Client);
        var end = await Sessions().StartAsync(_userId, Client);
        var idle = await Sessions().StartAsync(_userId, Client);

        // idle oturumu 31 dk önce son aktif olmuş gibi ayarla; diğer ikisi aktif.
        await using (var db = _db.CreateDbContext())
        {
            var s = await db.UserSessions.SingleAsync(x => x.Id == idle);
            s.LastActivityAtUtc = _time.Now.UtcDateTime.AddMinutes(-31);
            await db.SaveChangesAsync();
        }

        var active = await Admin().GetActiveSessionsAsync();
        Assert.Equal(2, active.Count);
        Assert.DoesNotContain(active, s => s.Id == idle);

        var result = await Admin().EndSessionAsync(end);

        Assert.True(result.Succeeded);
        Assert.False(await Sessions().ValidateAsync(end, _userId, recordActivity: true));
        Assert.True(await Sessions().ValidateAsync(keep, _userId, recordActivity: true));
        await using var check = _db.CreateDbContext();
        Assert.Contains(await check.AuditLogs.ToListAsync(), a => a.Action == AuditAction.SessionEnded);
        Assert.Contains(await check.SecurityEvents.ToListAsync(), e => e.Type == SecurityEventType.SessionRevoked);
    }

    [Fact]
    public async Task Ending_session_requires_security_manage()
    {
        var id = await Sessions().StartAsync(_userId, Client);
        _adminPermissions.AllowAll = false;

        Assert.False((await Admin().EndSessionAsync(id)).Succeeded);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin().GetActiveSessionsAsync());
        Assert.True(await Sessions().ValidateAsync(id, _userId, recordActivity: true));
    }

    [Fact]
    public void No_idle_timeout_permission_exists_in_catalog()
    {
        Assert.Contains(PermissionKeys.SessionNoIdleTimeout, PermissionKeys.All);
        Assert.Contains(PermissionCatalog.All, p => p.Key == PermissionKeys.SessionNoIdleTimeout);
    }
}
