using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Persistence.Seed;

public static class SeedExtensions
{
    /// <summary>Bekleyen migration'ları uygular: yayında boş veritabanı ilk açılışta tablolarıyla kurulsun.</summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<MesDbContext>().Database.MigrateAsync();
    }

    /// <summary>
    /// Program.cs'ten çağrılır. DbContext "scoped" bir servis olduğu için (her istekte yeni bir tane),
    /// uygulama açılışında elle bir scope açıp işimiz bitince kapatıyoruz.
    /// Sıra önemli: önce hat/makineler, sonra kullanıcılar (makine hesapları makinelere bağlanır), en son sahte geçmiş.
    /// </summary>
    public static async Task SeedDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var production = scope.ServiceProvider.GetRequiredService<ProductionSeeder>();
        await production.SeedPlantAsync();

        var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
        var machineAccounts = await seeder.SeedAsync();

        // Sahte üretim geçmişi sadece demo veritabanında: her makinenin kaydı kendi makine hesabının adıyla yazılır.
        var options = scope.ServiceProvider.GetRequiredService<IOptions<SeedOptions>>().Value;
        if (options.FillHistory)
        {
            await production.SeedDemoHistoryAsync(machineAccounts);
        }
    }
}
