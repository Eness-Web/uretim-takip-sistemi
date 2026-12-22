using System.Net;

namespace Mes.Infrastructure.Security;

/// <summary>
/// IP'yi tek biçime getirir: "::ffff:10.0.0.5" ile "10.0.0.5" aynı IP sayılsın, yoksa engel atlatılabilir.
/// Geçersiz/boş değer "unknown" olur (tüm bilinmeyenler tek kova).
/// </summary>
public static class IpAddressNormalizer
{
    public const string Unknown = "unknown";

    public static string Normalize(string? value) =>
        IPAddress.TryParse(value?.Trim(), out var ip) ? Normalize(ip) : Unknown;

    public static string Normalize(IPAddress? ip)
    {
        if (ip is null) return Unknown;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.ToString();
    }

    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = Normalize(value);
        return normalized != Unknown;
    }
}
