using Mes.Application.Account;
using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Security;
using Mes.Infrastructure.Authorization;
using Mes.Domain.Auditing;
using Mes.Infrastructure.Auditing;
using Mes.Infrastructure.Identity;
using Mes.Infrastructure.Persistence;
using Mes.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Mes.Tests.Infrastructure;

/// <summary>Giriş akışının güvenlik davranışları (bellek içi veritabanıyla).</summary>
public class AccountServiceTests
{
    private readonly ServiceProvider _provider;
    private static readonly ClientInfo Client = new("203.0.113.9", null);

    public AccountServiceTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddDbContextFactory<MesDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<MesDbContext>>().CreateDbContext());
        services.AddIdentityCore<AppUser>(IdentitySettings.Apply)
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<MesDbContext>()
            .AddSignInManager<AppSignInManager>()
            .AddDefaultTokenProviders();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Options.Create(new SecurityOptions()));
        services.AddScoped<LoginThrottle>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<IUserSessionService, UserSessionService>();
        services.AddScoped<AccountService>();
        _provider = services.BuildServiceProvider();
    }

    private AccountService Account() => _provider.CreateScope().ServiceProvider.GetRequiredService<AccountService>();

    private MesDbContext Db() => _provider.GetRequiredService<IDbContextFactory<MesDbContext>>().CreateDbContext();

    private async Task CreateUserAsync(string userName, string password)
    {
        using var scope = _provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        await userManager.CreateAsync(new AppUser { UserName = userName, FullName = userName, IsActive = true }, password);
    }

    [Fact]
    public async Task Login_WithVeryLongUnknownUserName_DoesNotThrow_AndIsAudited()
    {
        // Giriş 256 karaktere izin verir; denetim EntityId kolonu 100 karakter.
        // Uzun ad EntityId'ye yazılırsa kayıt taşıp 500 verirdi. Artık taşmamalı ve deneme loglanmalı.
        var longName = new string('x', 200);

        var result = await Account().LoginAsync(longName, "HerhangiSifre123", Client);

        Assert.Equal(LoginResult.InvalidCredentials, result);
        await using var db = Db();
        Assert.Contains(db.AuditLogs, a => a.Action == AuditAction.LoginFailed); // deneme kaydedildi
    }

    [Fact]
    public async Task Login_UnknownUser_ReturnsInvalidCredentials()
    {
        // Olmayan kullanıcıda da sahte hash doğrulaması yapılır (zaman farkını kapatmak için); hata vermemeli.
        var result = await Account().LoginAsync("yok-boyle-kullanici", "Sifre1234567", Client);

        Assert.Equal(LoginResult.InvalidCredentials, result);
    }

    [Fact]
    public async Task Login_ExistingUser_WrongPassword_ReturnsInvalidCredentials()
    {
        await CreateUserAsync("ayse", "DogruSifre123");

        var result = await Account().LoginAsync("ayse", "YanlisSifre123", Client);

        Assert.Equal(LoginResult.InvalidCredentials, result);
    }
}
