namespace Mes.Infrastructure.Security;

/// <summary>
/// appsettings "Security" bölümü. Fabrikalarda çok kullanıcı tek IP'den (NAT) çıkabildiği için
/// IP eşiği hesap eşiğinden (5) bilerek çok daha yüksektir.
/// </summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>Bu süre içinde...</summary>
    public int IpFailureWindowMinutes { get; set; } = 15;

    /// <summary>...aynı IP'den bu kadar başarısız giriş olursa IP geçici engellenir.</summary>
    public int IpFailureThreshold { get; set; } = 20;

    /// <summary>Otomatik (geçici) IP engelinin süresi.</summary>
    public int IpBlockMinutes { get; set; } = 15;

    /// <summary>
    /// X-Forwarded-For başlığına güvenilecek reverse proxy IP'leri. Boşsa başlık YOK sayılır ve
    /// bağlantının kendi IP'si kullanılır (aksi halde saldırgan sahte başlıkla IP'sini değiştirebilirdi).
    /// </summary>
    public string[] TrustedProxies { get; set; } = [];

    /// <summary>Bu kadar dakika etkileşim olmazsa oturum sunucuda kapanır ("süre sınırı yok" yetkisi olanlar hariç).</summary>
    public int SessionIdleMinutes { get; set; } = 30;

    /// <summary>Son aktivite veritabanına en fazla bu sıklıkla yazılır (her istekte yazmamak için).</summary>
    public int SessionActivityWriteSeconds { get; set; } = 60;

    /// <summary>
    /// Bu kadar saat hiç istek gelmeyen oturum terk edilmiş sayılır ve kapanır (sayfa/tarayıcı kapanmış).
    /// Açık sayfa dakikada bir kontrol ettiği için "süre sınırı yok" kullanıcıların açık ekranları etkilenmez.
    /// Cookie ömrüyle (8 saat) aynıdır: o sürede istek yoksa cookie zaten geçersizdir.
    /// </summary>
    public int SessionAbandonHours { get; set; } = 8;
}
