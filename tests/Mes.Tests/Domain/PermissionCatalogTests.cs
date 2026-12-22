using Mes.Domain.Authorization;

namespace Mes.Tests.Domain;

public class PermissionCatalogTests
{
    [Fact]
    public void EveryKey_HasExactlyOneDefinition()
    {
        var catalogKeys = PermissionCatalog.All.Select(d => d.Key).ToList();

        // PermissionKeys'e eklenip katalogda unutulan anahtar var mı?
        var missing = PermissionKeys.All.Except(catalogKeys);
        Assert.Empty(missing);

        // Katalogda olup PermissionKeys'te olmayan (yazım hatalı) anahtar var mı?
        var unknown = catalogKeys.Except(PermissionKeys.All);
        Assert.Empty(unknown);

        // Aynı anahtar katalogda iki kez tanımlanmış mı?
        Assert.Equal(catalogKeys.Count, catalogKeys.Distinct().Count());
    }

    [Fact]
    public void EveryDefinition_HasNameAndGroup()
    {
        Assert.All(PermissionCatalog.All, d =>
        {
            Assert.False(string.IsNullOrWhiteSpace(d.Name));
            Assert.False(string.IsNullOrWhiteSpace(d.Group));
        });
    }
}
