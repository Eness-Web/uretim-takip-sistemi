using Mes.Application.Auditing;
using Mes.Domain.Auditing;
using Mes.Infrastructure.Auditing;

namespace Mes.Tests.Infrastructure;

public class AuditLoggerTests
{
    [Fact]
    public async Task LogAsync_WritesEntry_WithUtcTimeAndJsonDetails()
    {
        var factory = new TestDbFactory();
        var fixedNow = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
        var logger = new AuditLogger(factory, new FixedTimeProvider(fixedNow));
        var userId = Guid.NewGuid();

        await logger.LogAsync(new AuditEntry(
            AuditAction.Deactivated, "User", userId.ToString(), userId, "test@example.com", new { Reason = "test" }));

        using var db = factory.CreateDbContext();
        var log = Assert.Single(db.AuditLogs);
        Assert.Equal(fixedNow.UtcDateTime, log.OccurredAtUtc);
        Assert.Equal(AuditAction.Deactivated, log.Action);
        Assert.Equal("test@example.com", log.UserName);
        Assert.Equal("{\"Reason\":\"test\"}", log.Details);
    }

    /// <summary>Testte saati sabitlemek için: "şimdi" her zaman aynı an.</summary>
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
