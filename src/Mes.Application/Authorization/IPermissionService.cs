namespace Mes.Application.Authorization;

/// <summary>
/// "Bu kullanıcıda X yetkisi var mı?" sorusunun tek cevap noktası.
/// Arayüz Application'da, gerçek veritabanı sorgusu Infrastructure'da.
/// </summary>
public interface IPermissionService
{
    /// <summary>Kullanıcı aktifse ve rollerinden biri bu yetkiye sahipse true.</summary>
    Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken ct = default);

    /// <summary>Kullanıcının rollerinden gelen tüm yetki anahtarları (pasifse boş).</summary>
    Task<IReadOnlySet<string>> GetPermissionsForUserAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Verilen rollerin birlikte taşıdığı tüm yetki anahtarları.</summary>
    Task<IReadOnlySet<string>> GetPermissionsForRolesAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken ct = default);
}
