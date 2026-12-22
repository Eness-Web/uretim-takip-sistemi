using System.Text.RegularExpressions;
using Mes.Domain.Authorization;

namespace Mes.Tests.Domain;

public class PermissionKeysTests
{
    [Fact]
    public void All_IsNotEmpty()
    {
        Assert.NotEmpty(PermissionKeys.All);
    }

    [Fact]
    public void All_HasNoDuplicates()
    {
        // İki sabite yanlışlıkla aynı metni verirsek, biri diğerinin yetkisini sessizce verir.
        var duplicates = PermissionKeys.All
            .GroupBy(k => k)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key);

        Assert.Empty(duplicates);
    }

    [Fact]
    public void All_KeysFollowNamingFormat()
    {
        // Biçim: "grup.eylem", küçük harf, tire serbest. Ör: "users.reset-password"
        var format = new Regex("^[a-z]+\\.[a-z-]+$");

        Assert.All(PermissionKeys.All, key => Assert.Matches(format, key));
    }

    [Fact]
    public void All_ContainsEveryConstant()
    {
        // Reflection'ın gerçekten sabitleri topladığını örnek bir anahtarla kontrol et.
        Assert.Contains(PermissionKeys.UsersManage, PermissionKeys.All);
    }
}
