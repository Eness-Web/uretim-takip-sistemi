using System.Security.Claims;
using Mes.Application.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace Mes.Web.Authorization;

/// <summary>
/// [Authorize(Policy = PermissionKeys.X)] görülen her yerde ASP.NET bu sınıfı çağırır.
/// Rol adına hiç bakmaz; cevabı veritabanındaki RolePermissions'tan IPermissionService verir.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IPermissionService _permissions;

    public PermissionAuthorizationHandler(IPermissionService permissions) => _permissions = permissions;

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var userIdText = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdText, out var userId))
        {
            return; // giriş yapmamış: Succeed çağrılmaz, erişim reddedilir
        }

        if (await _permissions.HasPermissionAsync(userId, requirement.PermissionKey))
        {
            context.Succeed(requirement);
        }
    }
}
