namespace Mes.Web.Display;

/// <summary>User-Agent metninden kısa cihaz adı: "Chrome · Windows" gibi. Sadece gösterim için, güvenlik kararı için değil.</summary>
public static class DeviceLabel
{
    public static string From(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent)) return "Bilinmiyor";

        var os = Has(userAgent, "Android") ? "Android"
            : Has(userAgent, "iPhone") || Has(userAgent, "iPad") ? "iOS"
            : Has(userAgent, "Windows") ? "Windows"
            : Has(userAgent, "Mac OS") ? "macOS"
            : Has(userAgent, "Linux") ? "Linux"
            : "Diğer";

        // Sıra önemli: Edge ve Opera metninde "Chrome" da geçer, Chrome metninde "Safari" de geçer.
        var browser = Has(userAgent, "Edg/") ? "Edge"
            : Has(userAgent, "OPR/") ? "Opera"
            : Has(userAgent, "Firefox/") ? "Firefox"
            : Has(userAgent, "Chrome/") ? "Chrome"
            : Has(userAgent, "Safari/") ? "Safari"
            : "Tarayıcı";

        return $"{browser} · {os}";
    }

    private static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
}
