using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Identity;

/// <summary>
/// Identity'nin SignInManager'ı + tek kural: pasif kullanıcı giriş yapamaz.
/// CanSignInAsync hem şifreyle girişte hem demo girişinde çağrılır, kontrol tek yerde kalır.
/// </summary>
public class AppSignInManager : SignInManager<AppUser>
{
    public AppSignInManager(
        UserManager<AppUser> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<AppUser> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<AppUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<AppUser> confirmation)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
    {
    }

    public override async Task<bool> CanSignInAsync(AppUser user)
    {
        if (!user.IsActive)
        {
            Logger.LogWarning("Pasif kullanıcı giriş denedi: {UserId}", user.Id);
            return false;
        }

        return await base.CanSignInAsync(user);
    }

    /// <summary>
    /// Açık oturumlar her ValidationInterval'de (1 dk) buradan geçer.
    /// Kullanıcı bu arada pasife alındıysa çerez geçersiz sayılır ve oturum kapanır.
    /// </summary>
    public override async Task<bool> ValidateSecurityStampAsync(AppUser? user, string? securityStamp)
    {
        return user is { IsActive: true } && await base.ValidateSecurityStampAsync(user, securityStamp);
    }
}
