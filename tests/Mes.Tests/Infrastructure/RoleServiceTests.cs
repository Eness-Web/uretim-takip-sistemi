using Mes.Application.Roles;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Infrastructure.Auditing;
using Mes.Infrastructure.Identity;
using Mes.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace Mes.Tests.Infrastructure;

public class RoleServiceTests
{
    private readonly Guid _actorId = Guid.NewGuid();
    private readonly TestDbFactory _db = new();
    private readonly FakePermissions _permissions = new();
    private readonly RoleService _service;

    public RoleServiceTests()
    {
        using (var db = _db.CreateDbContext())
        {
            // Yetki tablosunu katalogla doldur (seed'in yaptığı gibi).
            db.Permissions.AddRange(PermissionCatalog.All.Select(d => new Permission { Key = d.Key, Name = d.Name, Group = d.Group }));
            db.SaveChanges();
        }

        _service = new RoleService(_db, _permissions, new FakeCurrentUser(_actorId),
            new AuditLogger(_db, TimeProvider.System));
    }

    private static RoleEditModel Model(string name, params string[] keys) =>
        new() { Name = name, PermissionKeys = keys.ToHashSet() };

    private async Task<Guid> CreateAsync(string name, params string[] keys)
    {
        Assert.True((await _service.CreateAsync(Model(name, keys))).Succeeded);
        return (await _service.GetRolesAsync()).Single(r => r.Name == name).Id;
    }

    [Fact]
    public async Task Create_SavesRoleWithPermissions_AndWritesAudit()
    {
        var id = await CreateAsync("Kalite Sorumlusu", PermissionKeys.ProductionView, PermissionKeys.ReportsView);

        var role = (await _service.GetForEditAsync(id))!;
        Assert.Equal([PermissionKeys.ProductionView, PermissionKeys.ReportsView], role.PermissionKeys.Order());
        using var db = _db.CreateDbContext();
        Assert.Contains(db.AuditLogs, a => a.Action == AuditAction.Created && a.EntityId == id.ToString());
    }

    [Fact]
    public async Task Create_DuplicateName_IsRejected()
    {
        await CreateAsync("Bakım");

        var result = await _service.CreateAsync(Model("bakım"));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Create_WithoutPermission_IsDenied()
    {
        _permissions.AllowAll = false;

        var result = await _service.CreateAsync(Model("Bakım"));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Update_ChangesPermissions_AndLogsAddedAndRemoved()
    {
        var id = await CreateAsync("Planlama", PermissionKeys.ProductionView);
        var model = (await _service.GetForEditAsync(id))!;
        model.PermissionKeys = [PermissionKeys.ReportsView];

        var result = await _service.UpdateAsync(model);

        Assert.True(result.Succeeded, string.Join(", ", result.Errors));
        Assert.Equal([PermissionKeys.ReportsView], (await _service.GetForEditAsync(id))!.PermissionKeys);
        using var db = _db.CreateDbContext();
        var log = Assert.Single(db.AuditLogs, a => a.Action == AuditAction.PermissionsChanged);
        Assert.Contains(PermissionKeys.ReportsView, log.Details);
        Assert.Contains(PermissionKeys.ProductionView, log.Details);
    }

    [Fact]
    public async Task Update_CannotRemoveOwnRoleManagement()
    {
        var id = await CreateAsync("Yönetim", PermissionKeys.RolesManage, PermissionKeys.RolesView);
        using (var db = _db.CreateDbContext())
        {
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = _actorId, RoleId = id });
            db.SaveChanges();
        }

        var model = (await _service.GetForEditAsync(id))!;
        model.PermissionKeys.Remove(PermissionKeys.RolesManage);
        var result = await _service.UpdateAsync(model);

        Assert.False(result.Succeeded);
        Assert.Contains(PermissionKeys.RolesManage, (await _service.GetForEditAsync(id))!.PermissionKeys);
    }
}
