using Mes.Infrastructure.Identity;
using Mes.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Mes.Tests.Infrastructure;

public class AppSignInManagerTests
{
    /// <summary>Gerçek uygulamadaki Identity kurulumunun küçük bir kopyası, bellek içi veritabanıyla.</summary>
    private static AppSignInManager CreateSignInManager()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddDbContext<MesDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentityCore<AppUser>()
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<MesDbContext>()
            .AddSignInManager<AppSignInManager>();

        return services.BuildServiceProvider().CreateScope().ServiceProvider
            .GetRequiredService<AppSignInManager>();
    }

    [Fact]
    public async Task InactiveUser_CannotSignIn()
    {
        var signInManager = CreateSignInManager();

        Assert.False(await signInManager.CanSignInAsync(new AppUser { UserName = "x", IsActive = false }));
    }

    [Fact]
    public async Task ActiveUser_CanSignIn()
    {
        var signInManager = CreateSignInManager();

        Assert.True(await signInManager.CanSignInAsync(new AppUser { UserName = "x", IsActive = true }));
    }
}
