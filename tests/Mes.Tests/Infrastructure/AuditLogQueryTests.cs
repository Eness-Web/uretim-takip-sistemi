using Mes.Application.Auditing;
using Mes.Domain.Auditing;
using Mes.Infrastructure.Auditing;
using Mes.Infrastructure.Identity;

namespace Mes.Tests.Infrastructure;

public class AuditLogQueryTests
{
    private readonly TestDbFactory _db = new();
    private readonly FakePermissions _permissions = new();
    private readonly AuditLogQuery _query;
    private readonly Guid _targetUserId = Guid.NewGuid();

    public AuditLogQueryTests()
    {
        using var db = _db.CreateDbContext();
        db.Users.Add(new AppUser { Id = _targetUserId, FullName = "Hedef Kişi", Email = "hedef@example.com", UserName = "hedef@example.com" });
        for (var i = 1; i <= 30; i++)
        {
            db.AuditLogs.Add(new AuditLog
            {
                OccurredAtUtc = new DateTime(2026, 12, i % 2 == 0 ? 10 : 20, 12, 0, 0, DateTimeKind.Utc),
                UserName = i == 1 ? "baskasi@example.com" : "yonetici@example.com",
                Action = i <= 5 ? AuditAction.LoginFailed : AuditAction.Updated,
                EntityType = "User",
                EntityId = _targetUserId.ToString()
            });
        }

        db.SaveChanges();
        _query = new AuditLogQuery(_db, _permissions, new FakeCurrentUser(Guid.NewGuid()));
    }

    [Fact]
    public async Task Pages_NewestFirst_AndResolvesTargetName()
    {
        var page = await _query.SearchAsync(new AuditLogFilter { PageSize = 10 });

        Assert.Equal(30, page.TotalCount);
        Assert.Equal(3, page.PageCount);
        Assert.Equal(10, page.Items.Count);
        Assert.Equal(30, page.Items[0].Id);
        Assert.All(page.Items, i => Assert.Equal("Hedef Kişi", i.TargetName));
    }

    [Fact]
    public async Task Filters_ByActionDateAndSearch()
    {
        Assert.Equal(5, (await _query.SearchAsync(new AuditLogFilter { Action = AuditAction.LoginFailed })).TotalCount);
        Assert.Equal(15, (await _query.SearchAsync(new AuditLogFilter { From = new DateOnly(2026, 12, 20), To = new DateOnly(2026, 12, 20) })).TotalCount);
        Assert.Equal(1, (await _query.SearchAsync(new AuditLogFilter { Search = "baskasi" })).TotalCount);
        Assert.Equal(30, (await _query.SearchAsync(new AuditLogFilter { Search = "Hedef" })).TotalCount); // etkilenen kişinin adıyla
    }

    [Fact]
    public async Task WithoutPermission_Throws()
    {
        _permissions.AllowAll = false;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _query.SearchAsync(new AuditLogFilter()));
    }
}
