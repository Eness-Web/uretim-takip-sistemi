using Mes.Domain.Authorization;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace Mes.Tests.Infrastructure;

public class PermissionServiceTests
{
    private readonly TestDbFactory _factory = new();
    private readonly Guid _userId = Guid.NewGuid();

    /// <summary>Bir kullanıcı, bir rol ve role verilmiş tek bir yetki kurar.</summary>
    private void Arrange(bool userIsActive, string grantedKey)
    {
        using var db = _factory.CreateDbContext();
        var role = new AppRole { Id = Guid.NewGuid(), Name = "Test Rolü" };
        var permission = new Permission { Key = grantedKey, Name = "x", Group = "x" };

        db.Users.Add(new AppUser { Id = _userId, UserName = "test", FullName = "Test Kişi", IsActive = userIsActive });
        db.Roles.Add(role);
        db.Permissions.Add(permission);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = _userId, RoleId = role.Id });
        db.RolePermissions.Add(new RolePermission { RoleId = role.Id, Permission = permission });
        db.SaveChanges();
    }

    [Fact]
    public async Task ActiveUser_WithPermissionInRole_IsAllowed()
    {
        Arrange(userIsActive: true, grantedKey: PermissionKeys.UsersManage);
        var service = new PermissionService(_factory);

        Assert.True(await service.HasPermissionAsync(_userId, PermissionKeys.UsersManage));
    }

    [Fact]
    public async Task ActiveUser_WithoutThatPermission_IsDenied()
    {
        Arrange(userIsActive: true, grantedKey: PermissionKeys.ProductionView);
        var service = new PermissionService(_factory);

        Assert.False(await service.HasPermissionAsync(_userId, PermissionKeys.UsersManage));
    }

    [Fact]
    public async Task InactiveUser_IsDenied_EvenIfRoleHasPermission()
    {
        Arrange(userIsActive: false, grantedKey: PermissionKeys.UsersManage);
        var service = new PermissionService(_factory);

        Assert.False(await service.HasPermissionAsync(_userId, PermissionKeys.UsersManage));
    }

    [Fact]
    public async Task UnknownUser_IsDenied()
    {
        Arrange(userIsActive: true, grantedKey: PermissionKeys.UsersManage);
        var service = new PermissionService(_factory);

        Assert.False(await service.HasPermissionAsync(Guid.NewGuid(), PermissionKeys.UsersManage));
    }
}
