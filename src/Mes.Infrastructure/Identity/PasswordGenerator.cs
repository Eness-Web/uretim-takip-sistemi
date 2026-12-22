using System.Security.Cryptography;
using Mes.Application.Users;

namespace Mes.Infrastructure.Identity;

/// <summary>
/// Kriptografik rastgele (RandomNumberGenerator) 16 karakterli şifre. Random sınıfı tahmin edilebilir olduğu için kullanılmaz.
/// Karışan karakterler (0/O, 1/l/I) yok: şifre ekrandan okunup operatöre söylenebilsin.
/// </summary>
internal sealed class PasswordGenerator : IPasswordGenerator
{
    private const int Length = 16;
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%*?-";

    public string Generate()
    {
        // Her gruptan en az bir karakter garanti; kalanı tüm havuzdan.
        var chars = new List<char> { Pick(Upper), Pick(Lower), Pick(Digits), Pick(Symbols) };
        const string all = Upper + Lower + Digits + Symbols;
        while (chars.Count < Length)
        {
            chars.Add(Pick(all));
        }

        // Garanti karakterler hep başta kalmasın diye karıştır (Fisher–Yates).
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars.ToArray());
    }

    private static char Pick(string pool) => pool[RandomNumberGenerator.GetInt32(pool.Length)];
}
