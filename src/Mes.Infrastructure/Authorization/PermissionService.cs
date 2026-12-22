using Mes.Application.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Authorization;

internal sealed class PermissionService : IPermissionService
{
    // Blazor Server'da bir bağlantı (circuit) uzun yaşar; tek bir DbContext'i paylaşmak
    // aynı anda iki sorguda hata verir. Factory ile her sorguya kısa ömürlü bir context açıyoruz.
    private readonly IDbContextFactory<MesDbContext> _dbFactory;

    public PermissionService(IDbContextFactory<MesDbContext> dbFactory) => _dbFactory = dbFactory;

    public async Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        // Kullanıcı aktif mi + rollerinden birinde bu yetki var mı: tek SQL sorgusu.
        return await (
            from user in db.Users
            where user.Id == userId && user.IsActive
            join userRole in db.UserRoles on user.Id equals userRole.UserId
            join rolePermission in db.RolePermissions on userRole.RoleId equals rolePermission.RoleId
            where rolePermission.Permission.Key == permissionKey
            select rolePermission
        ).AnyAsync(ct);
    }

    public async Task<IReadOnlySet<string>> GetPermissionsForUserAsync(Guid userId, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var keys = await (
            from user in db.Users
            where user.Id == userId && user.IsActive
            join userRole in db.UserRoles on user.Id equals userRole.UserId
            join rolePermission in db.RolePermissions on userRole.RoleId equals rolePermission.RoleId
            select rolePermission.Permission.Key
        ).Distinct().ToListAsync(ct);

        return keys.ToHashSet();
    }

    public async Task<IReadOnlySet<string>> GetPermissionsForRolesAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken ct = default)
    {
        if (roleIds.Count == 0) return new HashSet<string>();

        await using var db = await _dbFactory.CreateDbContextAsync(ct);

        var keys = await (
            from rolePermission in db.RolePermissions
            where roleIds.Contains(rolePermission.RoleId)
            select rolePermission.Permission.Key
        ).Distinct().ToListAsync(ct);

        return keys.ToHashSet();
    }
}
