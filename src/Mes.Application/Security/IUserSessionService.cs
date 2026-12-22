using Mes.Domain.Security;

namespace Mes.Application.Security;

/// <summary>Oturum numarasının cookie'deki claim adı.</summary>
public static class SessionClaimTypes
{
    public const string SessionId = "mes:sid";
}

/// <summary>Girişte cihaz bilgisi: IP (güvenilir proxy'den geçmiş) ve tarayıcı.</summary>
public sealed record ClientInfo(string? IpAddress, string? UserAgent);

/// <summary>
/// Sunucu tarafı oturum takibi. Cookie tek başına yetmez: her istekte buradaki kayıt da geçerli olmalı.
/// Böylece çıkış, yönetici sonlandırması, pasife alma ve hareketsizlik anında etkili olur.
/// </summary>
public interface IUserSessionService
{
    /// <summary>Yeni oturum açar, numarasını döner (cookie'ye yazılır).</summary>
    Task<Guid> StartAsync(Guid userId, ClientInfo client);

    /// <summary>
    /// Oturum hâlâ geçerli mi? Süresi dolmuşsa burada kapatılır.
    /// <paramref name="recordActivity"/> true ise (kullanıcıdan gelen istek) son aktivite güncellenir.
    /// </summary>
    Task<bool> ValidateAsync(Guid sessionId, Guid userId, bool recordActivity);

    Task EndAsync(Guid sessionId, SessionEndReason reason, string? endedBy = null);

    /// <summary>Kullanıcının tüm açık oturumlarını kapatır (ör. pasife alınınca).</summary>
    Task EndAllForUserAsync(Guid userId, SessionEndReason reason, string? endedBy = null);
}
