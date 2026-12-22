using Mes.Domain.Authorization;
using Mes.Domain.Security;
using Mes.Infrastructure.Auditing;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Identity;
using Mes.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mes.Tests.Infrastructure;

/// <summary>Testte saati elle ilerletebilmek için.</summary>
internal sealed class FakeTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan by) => Now += by;
}

public class SecurityTests
{
    private const string Ip = "203.0.113.7";

    private readonly TestDbFactory _db = new();
    private readonly FakeTime _time = new(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));
    private readonly FakePermissions _permissions = new();
    private readonly Guid _adminId = Guid.NewGuid();

    private LoginThrottle Throttle() => new(_db, _time, Options.Create(new SecurityOptions
    {
        IpFailureThreshold = 20, IpFailureWindowMinutes = 15, IpBlockMinutes = 15
    }));

    private SecurityAdminService Admin() => new(_db,
        new PermissionGuard(_permissions, new FakeCurrentUser(_adminId)), new AuditLogger(_db, _time), _time,
        Options.Create(new SecurityOptions()));

    private async Task FailAsync(LoginThrottle throttle, int count, string ip = Ip)
    {
        for (var i = 0; i < count; i++)
        {
            await throttle.RecordAsync($"kisi{i}@example.com", null, ip, LoginFailureReason.WrongPassword);
        }
    }

    [Fact]
    public async Task Ip_is_blocked_only_when_threshold_is_reached()
    {
        var throttle = Throttle();

        await FailAsync(throttle, 19);
        Assert.False(await throttle.IsBlockedAsync(Ip));

        var blockedNow = await throttle.RecordAsync("x@example.com", null, Ip, LoginFailureReason.WrongPassword);

        Assert.True(blockedNow);
        Assert.True(await throttle.IsBlockedAsync(Ip));
        Assert.False(await throttle.IsBlockedAsync("198.51.100.1")); // başka IP etkilenmez
        await using var db = _db.CreateDbContext();
        Assert.Equal(SecurityEventType.IpBlockedAutomatically, (await db.SecurityEvents.SingleAsync()).Type);
    }

    [Fact]
    public async Task Failures_outside_window_are_not_counted()
    {
        var throttle = Throttle();
        await FailAsync(throttle, 15);
        _time.Advance(TimeSpan.FromMinutes(16));
        await FailAsync(throttle, 10);

        Assert.False(await throttle.IsBlockedAsync(Ip));
    }

    [Fact]
    public async Task Successful_logins_do_not_count_toward_ip_threshold()
    {
        // Ortak NAT: aynı IP'den çok kişi başarıyla girer; bu engel sebebi olmamalı.
        var throttle = Throttle();
        for (var i = 0; i < 50; i++) await throttle.RecordAsync("a@example.com", null, Ip, null);
        await FailAsync(throttle, 5);

        Assert.False(await throttle.IsBlockedAsync(Ip));
    }

    [Fact]
    public async Task Temporary_block_expires_and_old_failures_do_not_reblock()
    {
        var throttle = Throttle();
        await FailAsync(throttle, 20);
        Assert.True(await throttle.IsBlockedAsync(Ip));

        // Engel sürerken gelen istekler kaydedilir ama sayılmaz.
        await throttle.RecordAsync("x@example.com", null, Ip, LoginFailureReason.IpBlocked);

        _time.Advance(TimeSpan.FromMinutes(16));
        Assert.False(await throttle.IsBlockedAsync(Ip));

        await FailAsync(throttle, 1);
        Assert.False(await throttle.IsBlockedAsync(Ip));
    }

    [Fact]
    public async Task Admin_unblock_lifts_block_and_starts_count_fresh()
    {
        var throttle = Throttle();
        await FailAsync(throttle, 20);
        var block = Assert.Single(await Admin().GetActiveBlocksAsync());

        var result = await Admin().UnblockIpAsync(block.Id);

        Assert.True(result.Succeeded);
        Assert.False(await throttle.IsBlockedAsync(Ip));
        await FailAsync(throttle, 1);
        Assert.False(await throttle.IsBlockedAsync(Ip));
        await using var db = _db.CreateDbContext();
        Assert.Contains(await db.AuditLogs.ToListAsync(), a => a.Action == Mes.Domain.Auditing.AuditAction.IpUnblocked);
    }

    [Fact]
    public async Task Manual_block_is_permanent_and_normalizes_ip()
    {
        var result = await Admin().BlockIpAsync("::ffff:203.0.113.7", "Şüpheli tarama");

        Assert.True(result.Succeeded);
        _time.Advance(TimeSpan.FromDays(30));
        Assert.True(await Throttle().IsBlockedAsync(Ip));
        Assert.False((await Admin().BlockIpAsync(Ip, "tekrar")).Succeeded); // zaten kalıcı engelli
    }

    [Theory]
    [InlineData("", "neden")]
    [InlineData("abc", "neden")]
    [InlineData(Ip, "")]
    public async Task Manual_block_validates_input(string ip, string reason)
    {
        var result = await Admin().BlockIpAsync(ip, reason);

        Assert.False(result.Succeeded);
        Assert.False(await Throttle().IsBlockedAsync(Ip));
    }

    [Fact]
    public async Task Manage_actions_require_security_manage_permission()
    {
        _permissions.AllowAll = false;

        Assert.False((await Admin().BlockIpAsync(Ip, "neden")).Succeeded);
        Assert.False((await Admin().UnlockAccountAsync(Guid.NewGuid())).Succeeded);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin().GetActiveBlocksAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin().GetLoginAttemptsAsync(true));
    }

    [Fact]
    public async Task Unlock_clears_lockout_and_failed_count()
    {
        var userId = Guid.NewGuid();
        await using (var db = _db.CreateDbContext())
        {
            db.Users.Add(new AppUser
            {
                Id = userId, UserName = "op@example.com", Email = "op@example.com", FullName = "Test Operatör",
                LockoutEnd = _time.Now.AddMinutes(10), AccessFailedCount = 5
            });
            await db.SaveChangesAsync();
        }

        var locked = Assert.Single(await Admin().GetLockedAccountsAsync());
        Assert.Equal(userId, locked.UserId);

        var result = await Admin().UnlockAccountAsync(userId);

        Assert.True(result.Succeeded);
        Assert.Empty(await Admin().GetLockedAccountsAsync());
        await using var check = _db.CreateDbContext();
        var user = await check.Users.SingleAsync();
        Assert.Null(user.LockoutEnd);
        Assert.Equal(0, user.AccessFailedCount);
    }

    [Theory]
    [InlineData("::ffff:10.0.0.5", "10.0.0.5")]
    [InlineData(" 10.0.0.5 ", "10.0.0.5")]
    [InlineData("2001:db8::1", "2001:db8::1")]
    [InlineData("sahte", IpAddressNormalizer.Unknown)]
    [InlineData(null, IpAddressNormalizer.Unknown)]
    public void Ip_normalizer_maps_to_single_form(string? input, string expected) =>
        Assert.Equal(expected, IpAddressNormalizer.Normalize(input));

    [Fact]
    public void Account_lockout_is_5_attempts_for_10_minutes()
    {
        var options = new IdentityOptions();
        IdentitySettings.Apply(options);

        Assert.Equal(5, options.Lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(10), options.Lockout.DefaultLockoutTimeSpan);
    }

    [Fact]
    public void Security_permissions_exist()
    {
        Assert.Contains(PermissionKeys.SecurityView, PermissionKeys.All);
        Assert.Contains(PermissionKeys.SecurityManage, PermissionKeys.All);
    }
}
