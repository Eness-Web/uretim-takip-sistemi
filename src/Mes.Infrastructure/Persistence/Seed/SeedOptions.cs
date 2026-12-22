namespace Mes.Infrastructure.Persistence.Seed;

/// <summary>
/// appsettings'teki "Seed" bölümünün C# karşılığı (Options pattern).
/// Şifreler appsettings'e YAZILMAZ; geliştirmede user-secrets'tan gelir.
/// </summary>
public class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>true ise uygulama açılışında seed çalışır. Sadece geliştirme/demo ortamında açılır.</summary>
    public bool Enabled { get; set; }

    /// <summary>true ise son 45 günün sahte üretim kayıtları doldurulur. Sadece demo veritabanında açılır.</summary>
    public bool FillHistory { get; set; }

    public string? AdminPassword { get; set; }

    /// <summary>15 makine hesabının (AMakine1@example.com …) ortak seed şifresi.</summary>
    public string? OperatorPassword { get; set; }

    /// <summary>Diğer örnek hesaplar (deneme, hat mühendisi, fabrika direktörü). Şifre user-secrets'ta.</summary>
    public string? TestUserPassword { get; set; }
}
