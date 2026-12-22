using Mes.Application.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;

namespace Mes.Web.Authorization;

/// <summary>
/// Blazor Server'da sayfa açıkken tarayıcı yeni HTTP isteği atmaz; cookie kontrolü de çalışmaz.
/// Bu sınıf açık bağlantıyı (circuit) dakikada bir sunucudaki oturum kaydına karşı kontrol eder.
/// Oturum kapanmışsa (çıkış, yönetici, pasife alma, hareketsizlik) kullanıcı giriş ekranına döner.
/// Burada aktivite YAZILMAZ: sayfanın açık durması, kullanıcının aktif olduğu anlamına gelmez.
/// </summary>
public sealed class SessionRevalidatingAuthenticationStateProvider : RevalidatingServerAuthenticationStateProvider
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SessionRevalidatingAuthenticationStateProvider(ILoggerFactory loggerFactory, IServiceScopeFactory scopeFactory)
        : base(loggerFactory)
    {
        _scopeFactory = scopeFactory;
    }

    protected override TimeSpan RevalidationInterval => TimeSpan.FromMinutes(1);

    protected override async Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<IUserSessionService>();
        return await SessionCookieValidator.IsValidAsync(authenticationState.User, sessions, recordActivity: false);
    }
}
