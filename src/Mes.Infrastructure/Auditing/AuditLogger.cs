using System.Text.Json;
using Mes.Application.Auditing;
using Mes.Domain.Auditing;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Auditing;

internal sealed class AuditLogger : IAuditLogger
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly TimeProvider _clock;

    public AuditLogger(IDbContextFactory<MesDbContext> dbFactory, TimeProvider clock)
    {
        _dbFactory = dbFactory;
        _clock = clock;
    }

    public async Task LogAsync(AuditEntry entry, CancellationToken ct = default)
    {
        // Kendi context'i: çağıranın yarım kalmış değişiklikleriyle karışmasın.
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        db.AuditLogs.Add(new AuditLog
        {
            OccurredAtUtc = _clock.GetUtcNow().UtcDateTime,
            UserId = entry.UserId,
            UserName = entry.UserName,
            Action = entry.Action,
            EntityType = entry.EntityType,
            EntityId = entry.EntityId,
            Details = entry.Details is null ? null : JsonSerializer.Serialize(entry.Details)
        });

        await db.SaveChangesAsync(ct);
    }
}
