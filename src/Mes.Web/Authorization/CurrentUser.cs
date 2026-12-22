using System.Security.Claims;
using Mes.Application.Common;
using Mes.Infrastructure.Identity;
using Microsoft.AspNetCore.Components.Authorization;

namespace Mes.Web.Authorization;

/// <summary>
/// Oturumdaki kullanıcıyı Blazor'un AuthenticationStateProvider'ından okur.
/// HttpContext yerine bunu kullanıyoruz: interaktif (SignalR) modda HttpContext yoktur.
/// </summary>
public sealed class CurrentUser : ICurrentUser
{
    private readonly AuthenticationStateProvider _authState;

    public CurrentUser(AuthenticationStateProvider authState) => _authState = authState;

    public async Task<CurrentUserInfo> GetAsync()
    {
        var user = (await _authState.GetAuthenticationStateAsync()).User;
        var id = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : (Guid?)null;
        return new CurrentUserInfo(id, user.Identity?.Name ?? "(anonim)", user.FindFirstValue(AppUserClaimsPrincipalFactory.FullNameClaim));
    }
}
