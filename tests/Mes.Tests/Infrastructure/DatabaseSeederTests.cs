using Mes.Infrastructure.Identity;
using Mes.Infrastructure.Persistence;
using Mes.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Mes.Tests.Infrastructure;

/// <summary>
/// Seed'in "idempotent" olması: yeniden başlatma, yöneticinin elle yaptığı değişiklikleri geri almamalı.
/// </summary>
public class DatabaseSeederTests
{
    private readonly ServiceProvider _provider;

    public DatabaseSeederTests()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContextFactory<MesDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<MesDbContext>>().CreateDbContext());
        services.AddIdentityCore<AppUser>(IdentitySettings.Apply)
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<MesDbContext>()
            .AddDefaultTokenProviders();
        services.Configure<SeedOptions>(o =>
        {
            o.AdminPassword = "SeedYonetici123!";
            o.OperatorPassword = "SeedOperator123!";
            o.TestUserPassword = "SeedDeneme123!";
        });
        _provider = services.BuildServiceProvider();
    }

    private async Task SeedAsync()
    {
        using var scope = _provider.CreateScope();
        var seeder = ActivatorUtilities.CreateInstance<DatabaseSeeder>(scope.ServiceProvider);
        await seeder.SeedAsync();
    }

    private MesDbContext Db() => _provider.GetRequiredService<IDbContextFactory<MesDbContext>>().CreateDbContext();

    [Fact]
    public async Task Reseed_DoesNotRestoreAccessRemovedByAdmin()
    {
        await SeedAsync();

        // Yönetici "deneme" kullanıcısının tüm erişim alanını kaldırsın.
        await using (var db = Db())
        {
            var user = await db.Users.SingleAsync(u => u.NormalizedUserName == "DENEME");
            db.UserAccessGrants.RemoveRange(db.UserAccessGrants.Where(g => g.UserId == user.Id));
            await db.SaveChangesAsync();
        }

        await SeedAsync(); // yeniden başlatma

        await using (var db = Db())
        {
            var user = await db.Users.SingleAsync(u => u.NormalizedUserName == "DENEME");
            Assert.False(await db.UserAccessGrants.AnyAsync(g => g.UserId == user.Id)); // erişim geri gelmedi
        }
    }

    [Fact]
    public async Task Reseed_DoesNotRecreateAdmin_AfterRename()
    {
        await SeedAsync();

        // Yönetici hesabının adı panelden değiştirilsin.
        using (var scope = _provider.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var admin = await userManager.FindByNameAsync("yonetici");
            admin!.UserName = "patron";
            await userManager.UpdateAsync(admin);
        }

        await SeedAsync(); // yeniden başlatma

        await using var db = Db();
        // "yonetici" adıyla ikinci bir yönetici hesabı açılmamalı.
        Assert.Null(await db.Users.SingleOrDefaultAsync(u => u.NormalizedUserName == "YONETICI"));

        var adminRole = await db.Roles.SingleAsync(r => r.Name == "Sistem Yöneticisi");
        var adminCount = await db.UserRoles.CountAsync(ur => ur.RoleId == adminRole.Id);
        Assert.Equal(1, adminCount); // tek yönetici (adı değişmiş olan) kaldı
    }
}
