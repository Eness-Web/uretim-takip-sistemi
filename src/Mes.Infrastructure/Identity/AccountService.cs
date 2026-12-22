using Mes.Application.Account;
using System.Security.Claims;
using Mes.Application.Auditing;
using Mes.Application.Security;
using Mes.Domain.Auditing;
using Mes.Domain.Security;
using Mes.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;

namespace Mes.Infrastructure.Identity;

internal sealed class AccountService : IAccountService
{
    private readonly AppSignInManager _signInManager;
    private readonly UserManager<AppUser> _userManager;
    private readonly IAuditLogger _audit;
    private readonly LoginThrottle _throttle;
    private readonly IUserSessionService _sessions;

    public AccountService(
        AppSignInManager signInManager,
        UserManager<AppUser> userManager,
        IAuditLogger audit,
        LoginThrottle throttle,
        IUserSessionService sessions)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _audit = audit;
        _throttle = throttle;
        _sessions = sessions;
    }

    public async Task<LoginResult> LoginAsync(string userName, string password, ClientInfo client)
    {
        var ip = IpAddressNormalizer.Normalize(client.IpAddress);
        userName = userName?.Trim() ?? string.Empty;

        // Engelli IP: şifreye hiç bakılmaz (hesap kilitlenmesine de yol açmaz).
        if (await _throttle.IsBlockedAsync(ip))
        {
            await _throttle.RecordAsync(userName, null, ip, LoginFailureReason.IpBlocked);
            return LoginResult.IpBlocked;
        }

        var user = await _userManager.FindByNameAsync(userName);
        if (user is null)
        {
            await FailAsync(null, userName, ip, LoginFailureReason.UnknownUser, "Kullanıcı bulunamadı");
            return LoginResult.InvalidCredentials;
        }

        var wasLocked = await _userManager.IsLockedOutAsync(user);

        // Önce sadece şifreyi kontrol et (pasiflik ve kilit dahil), cookie'yi oturum açıldıktan sonra yaz.
        // lockoutOnFailure: true -> yanlış şifre sayacı artar, 5'te hesap 10 dk kilitlenir.
        var result = await _signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            await SignInWithSessionAsync(user, client);
            await _throttle.RecordAsync(userName, user.Id, ip, null);
            await _audit.LogAsync(new AuditEntry(AuditAction.LoginSucceeded, "User", user.Id.ToString(), user.Id, user.UserName!,
                new { Ip = ip }));
            return LoginResult.Succeeded;
        }

        if (result.IsLockedOut)
        {
            await FailAsync(user, userName, ip, LoginFailureReason.LockedOut, "Hesap kilitli");
            if (!wasLocked)
            {
                // Kilidi bu deneme koydu: güvenlik olayı olarak bir kez yaz.
                await _throttle.LogEventAsync(SecurityEventType.AccountLocked, ip, userName, user.Id,
                    "Art arda hatalı şifre nedeniyle hesap kilitlendi");
            }

            return LoginResult.LockedOut;
        }

        // Pasif kullanıcı (IsNotAllowed) ve yanlış şifre ekranda AYNI mesajı alır:
        // aksi halde şifreyi bilmeyen biri "bu hesap var ama pasif" bilgisini öğrenebilir.
        await FailAsync(user, userName, ip,
            result.IsNotAllowed ? LoginFailureReason.InactiveUser : LoginFailureReason.WrongPassword,
            result.IsNotAllowed ? "Pasif kullanıcı" : "Hatalı şifre");
        return LoginResult.InvalidCredentials;
    }

    public async Task LogoutAsync()
    {
        var principal = _signInManager.Context.User;
        if (Guid.TryParse(principal.FindFirstValue(SessionClaimTypes.SessionId), out var sessionId))
        {
            await _sessions.EndAsync(sessionId, SessionEndReason.Logout);
        }

        await _signInManager.SignOutAsync();
    }

    /// <summary>Sunucuda oturum kaydı açar ve numarasını cookie'ye claim olarak yazar.</summary>
    private async Task SignInWithSessionAsync(AppUser user, ClientInfo client)
    {
        var sessionId = await _sessions.StartAsync(user.Id, client);
        await _signInManager.SignInWithClaimsAsync(user, isPersistent: false,
            [new Claim(SessionClaimTypes.SessionId, sessionId.ToString())]);
    }

    private async Task FailAsync(AppUser? user, string attemptedName, string ip, LoginFailureReason reason, string text)
    {
        await _throttle.RecordAsync(attemptedName, user?.Id, ip, reason);
        await _audit.LogAsync(new AuditEntry(AuditAction.LoginFailed, "User", user?.Id.ToString() ?? attemptedName,
            user?.Id, attemptedName, new { Reason = text, Ip = ip }));
    }
}
