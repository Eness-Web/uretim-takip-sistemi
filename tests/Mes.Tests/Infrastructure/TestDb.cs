using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Tests.Infrastructure;

/// <summary>
/// Testler için bellek içi (in-memory) veritabanı. Her test kendi adıyla ayrı bir veritabanı alır,
/// böylece testler birbirinin verisini görmez. MySQL'e hiç bağlanmaz.
/// </summary>
internal sealed class TestDbFactory : IDbContextFactory<MesDbContext>
{
    private readonly DbContextOptions<MesDbContext> _options;

    public TestDbFactory(string? databaseName = null)
    {
        _options = new DbContextOptionsBuilder<MesDbContext>()
            .UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString())
            .Options;
    }

    public MesDbContext CreateDbContext() => new(_options);
}
