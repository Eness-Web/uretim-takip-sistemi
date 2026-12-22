using System.Security.Claims;
using Mes.Application.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace Mes.Web.Authorization;

/// <summary>
/// Her HTTP isteğinde çalışır (sayfa açma, sayfa geçişi, aktivite sinyali).
/// Önce Identity'nin güvenlik damgası kontrolü, sonra sunucudaki oturum kaydı kontrol edilir.
/// Kayıt bitmiş veya süresi dolmuşsa cookie reddedilir ve silinir.
/// </summary>
public static class SessionCookieValidator
{
    /// <summary>Açık sayfanın dakikalık durum sorusu; kullanıcı etkileşimi olmadığı için aktivite sayılmaz.</summary>
    public const string StatusPath = "/session/status";

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal is null)
        {
            return; // damga kontrolü zaten reddetti
        }

        var sessions = context.HttpContext.RequestServices.GetRequiredService<IUserSessionService>();
        var recordActivity = !context.HttpContext.Request.Path.StartsWithSegments(StatusPath);
        if (!await IsValidAsync(context.Principal, sessions, recordActivity))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    }

    /// <summary>Oturum numarası olmayan (eski) cookie'ler de geçersizdir.</summary>
    public static Task<bool> IsValidAsync(ClaimsPrincipal principal, IUserSessionService sessions, bool recordActivity)
    {
        if (!Guid.TryParse(principal.FindFirstValue(SessionClaimTypes.SessionId), out var sessionId) ||
            !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Task.FromResult(false);
        }

        return sessions.ValidateAsync(sessionId, userId, recordActivity);
    }
}
