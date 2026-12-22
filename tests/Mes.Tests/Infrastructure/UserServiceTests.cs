using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Users;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Infrastructure.Auditing;
using Mes.Infrastructure.Identity;
using Mes.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Mes.Tests.Infrastructure;

public class UserServiceTests
{
    private readonly Guid _actorId = Guid.NewGuid();
    private readonly FakePermissions _permissions = new();
    private readonly ServiceProvider _provider;

    public UserServiceTests()
    {
        // Gerçek uygulamadaki kurulumun küçük bir kopyası; MySQL yerine bellek içi veritabanı.
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection(); // şifre sıfırlama anahtarı üretmek için (uygulamada ASP.NET ekliyor)
        services.AddDbContextFactory<MesDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<MesDbContext>>().CreateDbContext());
        services.AddIdentityCore<AppUser>(IdentitySettings.Apply) // uygulamayla aynı şifre kuralları
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<MesDbContext>()
            .AddErrorDescriber<TurkishIdentityErrorDescriber>()
            .AddDefaultTokenProviders();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPermissionService>(_permissions);
        services.AddSingleton<ICurrentUser>(new FakeCurrentUser(_actorId));
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<Mes.Application.Security.IUserSessionService, Mes.Infrastructure.Security.UserSessionService>();
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new Mes.Infrastructure.Security.SecurityOptions()));
        services.AddScoped<IUserService, UserService>();
        _provider = services.BuildServiceProvider();
    }

    private IUserService Service => _provider.CreateScope().ServiceProvider.GetRequiredService<IUserService>();

    private MesDbContext Db => _provider.GetRequiredService<IDbContextFactory<MesDbContext>>().CreateDbContext();

    private async Task<Guid> CreateRoleAsync(string name)
    {
        using var scope = _provider.CreateScope();
        var role = new AppRole { Name = name };
        await scope.ServiceProvider.GetRequiredService<RoleManager<AppRole>>().CreateAsync(role);
        return role.Id;
    }

    private static UserEditModel NewUser(params Guid[] roleIds) => new()
    {
        FullName = "Test Kişi",
        UserName = "kisi",
        Password = "GucluSifre123",
        RoleIds = roleIds.ToList()
    };

    [Fact]
    public async Task Create_AddsUserWithRoles_AndWritesAudit()
    {
        var roleId = await CreateRoleAsync("Test Rolü");

        var result = await Service.CreateAsync(NewUser(roleId));

        Assert.True(result.Succeeded, string.Join(", ", result.Errors));
        var user = Assert.Single(await Service.GetUsersAsync());
        Assert.True(user.IsActive);
        Assert.Equal(["Test Rolü"], user.Roles);
        Assert.Contains(Db.AuditLogs, a => a.Action == AuditAction.Created && a.UserId == _actorId);
    }

    [Fact]
    public async Task UserName_IsIndependentFromEmail_AndCannotContainAt()
    {
        var plain = NewUser();
        plain.UserName = "AMakine1"; // e-posta girilmedi
        Assert.True((await Service.CreateAsync(plain)).Succeeded);
        Assert.Equal("AMakine1", Assert.Single(await Service.GetUsersAsync()).UserName);

        var sameName = NewUser();
        sameName.UserName = "amakine1"; // büyük/küçük harf fark etmez
        Assert.False((await Service.CreateAsync(sameName)).Succeeded);

        var mail = NewUser();
        mail.UserName = "kisi@example.com";
        Assert.False((await Service.CreateAsync(mail)).Succeeded);
    }

    [Fact]
    public async Task Create_WithoutPermission_IsDenied()
    {
        _permissions.AllowAll = false;

        var result = await Service.CreateAsync(NewUser());

        Assert.False(result.Succeeded);
        Assert.Empty(Db.Users);
    }

    [Fact]
    public async Task Create_WithWeakPassword_ReturnsTurkishErrorsFromIdentity()
    {
        var model = NewUser();
        model.Password = "kisa";

        var result = await Service.CreateAsync(model);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Contains("en az 10 karakter"));
    }

    [Fact]
    public async Task Deactivate_SetsInactive_NeverDeletes_AndWritesAudit()
    {
        await Service.CreateAsync(NewUser());
        var userId = (await Service.GetUsersAsync())[0].Id;

        var result = await Service.SetActiveAsync(userId, isActive: false);

        Assert.True(result.Succeeded);
        var user = Assert.Single(Db.Users); // hâlâ duruyor
        Assert.False(user.IsActive);
        Assert.Contains(Db.AuditLogs, a => a.Action == AuditAction.Deactivated && a.EntityId == userId.ToString());
    }

    [Fact]
    public async Task Deactivate_EndsAllOpenSessions()
    {
        await Service.CreateAsync(NewUser());
        var userId = (await Service.GetUsersAsync())[0].Id;
        var sessions = _provider.CreateScope().ServiceProvider.GetRequiredService<Mes.Application.Security.IUserSessionService>();
        var sessionId = await sessions.StartAsync(userId, new Mes.Application.Security.ClientInfo("10.0.0.1", null));

        await Service.SetActiveAsync(userId, isActive: false);

        Assert.False(await sessions.ValidateAsync(sessionId, userId, recordActivity: true));
        Assert.Equal(Mes.Domain.Security.SessionEndReason.UserDeactivated, Assert.Single(Db.UserSessions).EndReason);
    }

    [Fact]
    public async Task Deactivate_Self_IsRejected()
    {
        var result = await Service.SetActiveAsync(_actorId, isActive: false);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ResetPassword_WritesAudit_WithoutPassword()
    {
        await Service.CreateAsync(NewUser());
        var userId = (await Service.GetUsersAsync())[0].Id;

        var result = await Service.ResetPasswordAsync(userId, "YeniSifre456");

        Assert.True(result.Succeeded, string.Join(", ", result.Errors));
        var log = Assert.Single(Db.AuditLogs, a => a.Action == AuditAction.PasswordReset);
        Assert.DoesNotContain("YeniSifre456", log.Details ?? string.Empty);
    }

    [Fact]
    public async Task Update_ChangesRoles_AndRecordsAddedAndRemoved()
    {
        var oldRole = await CreateRoleAsync("Eski Rol");
        var newRole = await CreateRoleAsync("Yeni Rol");
        await Service.CreateAsync(NewUser(oldRole));
        var userId = (await Service.GetUsersAsync())[0].Id;

        var model = (await Service.GetForEditAsync(userId))!;
        model.RoleIds = [newRole];
        var result = await Service.UpdateAsync(model);

        Assert.True(result.Succeeded, string.Join(", ", result.Errors));
        Assert.Equal(["Yeni Rol"], (await Service.GetUsersAsync())[0].Roles);
        var log = Assert.Single(Db.AuditLogs, a => a.Action == AuditAction.Updated);
        Assert.Contains("Eski Rol", log.Details);
        Assert.Contains("Yeni Rol", log.Details);
    }

    // --- Yetki yükseltme engeli (kullanıcı kendinden daha yetkili hesap yapamaz / ele geçiremez) ---

    [Fact]
    public async Task Create_CannotAssignRoleWithPermissionsActorLacks_IsDenied()
    {
        // İşlemi yapanda sadece "kullanıcı yönet" var; rol atama yetkisi (roles.manage) yok.
        _permissions.UserPermissions[_actorId] = [PermissionKeys.UsersManage];
        var powerfulRole = await CreateRoleAsync("Yönetici");
        _permissions.RolePermissions[powerfulRole] = [PermissionKeys.RolesManage];

        var result = await Service.CreateAsync(NewUser(powerfulRole));

        Assert.False(result.Succeeded);
        Assert.Empty(Db.Users); // yükseltme engellendi, kullanıcı hiç oluşmadı
    }

    [Fact]
    public async Task Create_CanAssignRoleWithinActorPermissions_Succeeds()
    {
        _permissions.UserPermissions[_actorId] = [PermissionKeys.UsersManage, PermissionKeys.ProductionView];
        var role = await CreateRoleAsync("İzleyici");
        _permissions.RolePermissions[role] = [PermissionKeys.ProductionView];

        var result = await Service.CreateAsync(NewUser(role));

        Assert.True(result.Succeeded, string.Join(", ", result.Errors));
    }

    [Fact]
    public async Task ResetPassword_CannotTargetMorePrivilegedUser_IsDenied()
    {
        // Önce yönetici (tüm yetkiler) güçlü bir kullanıcı oluştursun.
        await Service.CreateAsync(NewUser());
        var targetId = (await Service.GetUsersAsync())[0].Id;

        // İşlemi yapan artık kısıtlı; hedef, onda olmayan bir yetkiye sahip.
        _permissions.UserPermissions[_actorId] = [PermissionKeys.UsersResetPassword];
        _permissions.UserPermissions[targetId] = [PermissionKeys.RolesManage];

        var result = await Service.ResetPasswordAsync(targetId, "BambaskaSifre789");

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Update_CannotRaiseUserToRoleBeyondActor_IsDenied()
    {
        await Service.CreateAsync(NewUser());
        var targetId = (await Service.GetUsersAsync())[0].Id;
        var powerfulRole = await CreateRoleAsync("Yönetici");
        _permissions.RolePermissions[powerfulRole] = [PermissionKeys.RolesManage];
        _permissions.UserPermissions[_actorId] = [PermissionKeys.UsersManage];

        var model = (await Service.GetForEditAsync(targetId))!;
        model.RoleIds = [powerfulRole];
        var result = await Service.UpdateAsync(model);

        Assert.False(result.Succeeded);
    }
}
