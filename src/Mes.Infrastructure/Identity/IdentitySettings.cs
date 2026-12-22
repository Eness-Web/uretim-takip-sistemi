using Microsoft.AspNetCore.Identity;

namespace Mes.Infrastructure.Identity;

/// <summary>Şifre/lockout kuralları tek yerde: uygulama da testler de aynısını kullanır.</summary>
public static class IdentitySettings
{
    public static void Apply(IdentityOptions options)
    {
        // Şifre kuralları
        options.Password.RequiredLength = 10;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = false;

        // Lockout: 5 yanlış denemede 10 dakika kilit (docs/GELISTIRME_TALIMATLARI.md §8). Yeni kullanıcılar için de açık.
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
        options.Lockout.AllowedForNewUsers = true;

        // Girişte kullanıcı adı kullanılır (ör. AMakine1); e-posta isteğe bağlı iletişim bilgisidir.
        // '@' yasak: kullanıcı adı ile e-posta karışmasın. Büyük/küçük harf fark etmez.
        options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._";
        options.User.RequireUniqueEmail = false;
    }
}
