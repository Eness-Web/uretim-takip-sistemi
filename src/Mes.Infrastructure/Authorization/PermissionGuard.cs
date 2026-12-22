using Mes.Application.Authorization;
using Mes.Application.Common;

namespace Mes.Infrastructure.Authorization;

/// <summary>
/// Servislerde tekrar eden "işlemi yapan kim, şu yetkisi var mı?" kontrolü tek yerde.
/// UI butonu gizlese bile asıl kontrol burada, sunucuda yapılır.
/// </summary>
internal sealed class PermissionGuard
{
    public const string DeniedMessage = "Bu işlem için yetkiniz yok.";

    private readonly IPermissionService _permissions;
    private readonly ICurrentUser _currentUser;

    public PermissionGuard(IPermissionService permissions, ICurrentUser currentUser)
    {
        _permissions = permissions;
        _currentUser = currentUser;
    }

    public Task<CurrentUserInfo> GetActorAsync() => _currentUser.GetAsync();

    public async Task<bool> HasAsync(CurrentUserInfo actor, string key) =>
        actor.UserId is { } id && await _permissions.HasPermissionAsync(id, key);

    /// <summary>Yetki yoksa UnauthorizedAccessException (okuma işlemleri için).</summary>
    public async Task<CurrentUserInfo> RequireAsync(string key)
    {
        var actor = await GetActorAsync();
        if (!await HasAsync(actor, key))
        {
            throw new UnauthorizedAccessException(DeniedMessage);
        }

        return actor;
    }
}
