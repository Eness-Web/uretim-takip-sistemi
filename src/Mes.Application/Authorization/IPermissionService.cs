namespace Mes.Application.Authorization;

/// <summary>
/// "Bu kullanıcıda X yetkisi var mı?" sorusunun tek cevap noktası.
/// Arayüz Application'da, gerçek veritabanı sorgusu Infrastructure'da.
/// </summary>
public interface IPermissionService
{
    /// <summary>Kullanıcı aktifse ve rollerinden biri bu yetkiye sahipse true.</summary>
    Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken ct = default);
}
