using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Roles;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Identity;

internal sealed class RoleService : IRoleService
{
    private const string EntityType = "Role";
    private static readonly OperationResult Denied = OperationResult.Fail("Bu işlem için yetkiniz yok.");

    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly IPermissionService _permissions;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLogger _audit;

    public RoleService(
        IDbContextFactory<MesDbContext> dbFactory,
        IPermissionService permissions,
        ICurrentUser currentUser,
        IAuditLogger audit)
    {
        _dbFactory = dbFactory;
        _permissions = permissions;
        _currentUser = currentUser;
        _audit = audit;
    }

    public async Task<IReadOnlyList<RoleListItem>> GetRolesAsync()
    {
        await RequireAsync(PermissionKeys.RolesView);
        await using var db = await _dbFactory.CreateDbContextAsync();

        return await db.Roles.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new RoleListItem(
                r.Id,
                r.Name!,
                r.Description,
                db.UserRoles.Count(ur => ur.RoleId == r.Id),
                db.RolePermissions.Count(rp => rp.RoleId == r.Id)))
            .ToListAsync();
    }

    public async Task<RoleEditModel?> GetForEditAsync(Guid id)
    {
        await RequireAsync(PermissionKeys.RolesView);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (role is null)
        {
            return null;
        }

        var keys = await db.RolePermissions
            .Where(rp => rp.RoleId == id)
            .Select(rp => rp.Permission.Key)
            .ToListAsync();

        return new RoleEditModel
        {
            Id = role.Id,
            Name = role.Name!,
            Description = role.Description,
            PermissionKeys = keys.ToHashSet()
        };
    }

    public async Task<IReadOnlyList<PermissionItem>> GetPermissionsAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var items = await db.Permissions.AsNoTracking()
            .Select(p => new PermissionItem(p.Key, p.Name, p.Group, p.Description))
            .ToListAsync();

        // Ekranda katalogdaki sırayla görünsün (gruplar dağılmasın).
        var order = PermissionCatalog.All.Select((d, i) => (d.Key, i)).ToDictionary(x => x.Key, x => x.i);
        return items.OrderBy(p => order.GetValueOrDefault(p.Key, int.MaxValue)).ToList();
    }

    public async Task<OperationResult> CreateAsync(RoleEditModel model)
    {
        var actor = await _currentUser.GetAsync();
        if (!await HasAsync(actor, PermissionKeys.RolesManage)) return Denied;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var name = model.Name.Trim();
        var normalized = name.ToUpperInvariant();
        if (await db.Roles.AnyAsync(r => r.NormalizedName == normalized))
        {
            return OperationResult.Fail($"'{name}' adında bir rol zaten var.");
        }

        var permissionIds = await GetPermissionIdsAsync(db, model.PermissionKeys);
        var role = new AppRole
        {
            Id = Guid.NewGuid(),
            Name = name,
            NormalizedName = normalized,
            Description = Clean(model.Description),
            ConcurrencyStamp = Guid.NewGuid().ToString()
        };

        db.Roles.Add(role);
        db.RolePermissions.AddRange(permissionIds.Select(pid => new RolePermission { RoleId = role.Id, PermissionId = pid }));
        await db.SaveChangesAsync();

        await LogAsync(actor, AuditAction.Created, role.Id, new
        {
            role.Name,
            role.Description,
            Permissions = model.PermissionKeys.Order().ToList()
        });
        return OperationResult.Ok();
    }

    public async Task<OperationResult> UpdateAsync(RoleEditModel model)
    {
        var actor = await _currentUser.GetAsync();
        if (!await HasAsync(actor, PermissionKeys.RolesManage)) return Denied;
        if (model.Id is not { } id) return OperationResult.Fail("Rol bulunamadı.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id);
        if (role is null) return OperationResult.Fail("Rol bulunamadı.");

        var name = model.Name.Trim();
        var normalized = name.ToUpperInvariant();
        if (await db.Roles.AnyAsync(r => r.Id != id && r.NormalizedName == normalized))
        {
            return OperationResult.Fail($"'{name}' adında bir rol zaten var.");
        }

        var wantedKeys = await db.Permissions
            .Where(p => model.PermissionKeys.Contains(p.Key))
            .Select(p => p.Key)
            .ToListAsync();

        // Kendini kilitleme koruması: kişi bu rol üzerinden "roles.manage" alıyorsa ve
        // başka hiçbir rolünde yoksa, bu yetkiyi rolden çıkaramaz. Yoksa kimse rolleri düzenleyemez hale gelebilir.
        if (!wantedKeys.Contains(PermissionKeys.RolesManage) && actor.UserId is { } actorId)
        {
            var keepsViaOtherRole = await (
                from ur in db.UserRoles
                join rp in db.RolePermissions on ur.RoleId equals rp.RoleId
                where ur.UserId == actorId && ur.RoleId != id && rp.Permission.Key == PermissionKeys.RolesManage
                select rp).AnyAsync();
            var isInThisRole = await db.UserRoles.AnyAsync(ur => ur.UserId == actorId && ur.RoleId == id);

            if (isInThisRole && !keepsViaOtherRole)
            {
                return OperationResult.Fail("Kendi rol yönetimi yetkinizi kaldıramazsınız.");
            }
        }

        var currentLinks = await db.RolePermissions.Include(rp => rp.Permission).Where(rp => rp.RoleId == id).ToListAsync();
        var currentKeys = currentLinks.Select(rp => rp.Permission.Key).ToList();
        var added = wantedKeys.Except(currentKeys).Order().ToList();
        var removed = currentKeys.Except(wantedKeys).Order().ToList();

        var before = new { role.Name, role.Description };
        role.Name = name;
        role.NormalizedName = normalized;
        role.Description = Clean(model.Description);

        db.RolePermissions.RemoveRange(currentLinks.Where(rp => removed.Contains(rp.Permission.Key)));
        var addIds = await GetPermissionIdsAsync(db, added);
        db.RolePermissions.AddRange(addIds.Select(pid => new RolePermission { RoleId = id, PermissionId = pid }));
        await db.SaveChangesAsync();

        if (before.Name != role.Name || before.Description != role.Description)
        {
            await LogAsync(actor, AuditAction.Updated, id, new { Before = before, After = new { role.Name, role.Description } });
        }

        if (added.Count > 0 || removed.Count > 0)
        {
            await LogAsync(actor, AuditAction.PermissionsChanged, id, new { Role = role.Name, Added = added, Removed = removed });
        }

        return OperationResult.Ok();
    }

    private static Task<List<int>> GetPermissionIdsAsync(MesDbContext db, IEnumerable<string> keys)
    {
        var list = keys.ToList();
        return db.Permissions.Where(p => list.Contains(p.Key)).Select(p => p.Id).ToListAsync();
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private async Task<bool> HasAsync(CurrentUserInfo actor, string key) =>
        actor.UserId is { } userId && await _permissions.HasPermissionAsync(userId, key);

    private async Task RequireAsync(string key)
    {
        if (!await HasAsync(await _currentUser.GetAsync(), key))
        {
            throw new UnauthorizedAccessException("Bu işlem için yetkiniz yok.");
        }
    }

    private Task LogAsync(CurrentUserInfo actor, AuditAction action, Guid roleId, object? details) =>
        _audit.LogAsync(new AuditEntry(action, EntityType, roleId.ToString(), actor.UserId, actor.UserName, details));
}
