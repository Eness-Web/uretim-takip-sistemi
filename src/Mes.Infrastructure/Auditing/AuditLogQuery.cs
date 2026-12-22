using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Domain.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Auditing;

internal sealed class AuditLogQuery : IAuditLogQuery
{
    private const int MaxPageSize = 100;

    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly IPermissionService _permissions;
    private readonly ICurrentUser _currentUser;

    public AuditLogQuery(IDbContextFactory<MesDbContext> dbFactory, IPermissionService permissions, ICurrentUser currentUser)
    {
        _dbFactory = dbFactory;
        _permissions = permissions;
        _currentUser = currentUser;
    }

    public async Task<PagedResult<AuditLogItem>> SearchAsync(AuditLogFilter filter)
    {
        var actor = await _currentUser.GetAsync();
        if (actor.UserId is not { } actorId || !await _permissions.HasPermissionAsync(actorId, PermissionKeys.AuditLogView))
        {
            throw new UnauthorizedAccessException("Bu işlem için yetkiniz yok.");
        }

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, MaxPageSize);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = db.AuditLogs.AsNoTracking().AsQueryable();

        if (filter.From is { } from)
        {
            var fromUtc = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(a => a.OccurredAtUtc >= fromUtc);
        }

        if (filter.To is { } to)
        {
            var toUtc = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); // bitiş günü dahil
            query = query.Where(a => a.OccurredAtUtc < toUtc);
        }

        if (filter.Action is { } action)
        {
            query = query.Where(a => a.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();

            // Aranan isimle eşleşen kullanıcı/rol Id'leri: "bu kişinin kaydına kim dokundu?" sorusu için.
            var userIds = await db.Users.Where(u => u.FullName.Contains(term) || u.UserName!.Contains(term))
                .Select(u => u.Id.ToString()).ToListAsync();
            var roleIds = await db.Roles.Where(r => r.Name!.Contains(term))
                .Select(r => r.Id.ToString()).ToListAsync();
            var targetIds = userIds.Concat(roleIds).ToList();

            query = query.Where(a => a.UserName.Contains(term) || targetIds.Contains(a.EntityId));
        }

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        // Etkilenen kaydın Id'sini okunur ada çevir (sadece bu sayfadakiler için, tek sorguda).
        var ids = rows.Select(r => Guid.TryParse(r.EntityId, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).Distinct().ToList();
        var userNames = await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id.ToString(), u => u.FullName);
        var roleNames = await db.Roles.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id.ToString(), r => r.Name!);

        var items = rows.Select(r => new AuditLogItem(
                r.Id,
                r.OccurredAtUtc,
                r.UserName,
                r.Action,
                r.EntityType,
                userNames.GetValueOrDefault(r.EntityId) ?? roleNames.GetValueOrDefault(r.EntityId) ?? r.EntityId,
                r.Details))
            .ToList();

        return new PagedResult<AuditLogItem>(items, total, page, pageSize);
    }
}
