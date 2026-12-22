using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Security;
using Mes.Application.Users;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Security;
using Mes.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Mes.Infrastructure.Identity;

internal sealed class UserService : IUserService
{
    private const string EntityType = "User";
    private static readonly OperationResult Denied = OperationResult.Fail("Bu işlem için yetkiniz yok.");

    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IPermissionService _permissions;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLogger _audit;
    private readonly TimeProvider _clock;
    private readonly IUserSessionService _sessions;

    public UserService(
        IDbContextFactory<MesDbContext> dbFactory,
        IServiceScopeFactory scopeFactory,
        IPermissionService permissions,
        ICurrentUser currentUser,
        IAuditLogger audit,
        TimeProvider clock,
        IUserSessionService sessions)
    {
        _dbFactory = dbFactory;
        _scopeFactory = scopeFactory;
        _permissions = permissions;
        _currentUser = currentUser;
        _audit = audit;
        _clock = clock;
        _sessions = sessions;
    }

    // ---------------- Okuma ----------------

    public async Task<IReadOnlyList<UserListItem>> GetUsersAsync()
    {
        await RequireAsync(PermissionKeys.UsersView);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var users = await db.Users.AsNoTracking()
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.UserName, u.IsActive, u.LockoutEnd, u.CreatedAtUtc })
            .ToListAsync();

        var rolesByUser = (await (
                from ur in db.UserRoles
                join r in db.Roles on ur.RoleId equals r.Id
                select new { ur.UserId, r.Name })
            .ToListAsync())
            .ToLookup(x => x.UserId, x => x.Name!);

        var now = _clock.GetUtcNow();
        return users
            .Select(u => new UserListItem(
                u.Id, u.FullName, u.UserName ?? string.Empty, u.IsActive,
                u.LockoutEnd > now,
                rolesByUser[u.Id].Order().ToList(),
                u.CreatedAtUtc))
            .ToList();
    }

    public async Task<UserEditModel?> GetForEditAsync(Guid id)
    {
        await RequireAsync(PermissionKeys.UsersManage);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (user is null)
        {
            return null;
        }

        return new UserEditModel
        {
            Id = user.Id,
            FullName = user.FullName,
            UserName = user.UserName ?? string.Empty,
            Email = user.Email,
            RoleIds = await db.UserRoles.Where(ur => ur.UserId == id).Select(ur => ur.RoleId).ToListAsync()
        };
    }

    public async Task<IReadOnlyList<RoleOption>> GetRolesAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Roles.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new RoleOption(r.Id, r.Name!))
            .ToListAsync();
    }

    // ---------------- Yazma ----------------

    public async Task<OperationResult> CreateAsync(UserEditModel model)
    {
        var actor = await _currentUser.GetAsync();
        if (!await HasAsync(actor, PermissionKeys.UsersManage)) return Denied;
        if (string.IsNullOrWhiteSpace(model.Password)) return OperationResult.Fail("Şifre gerekli.");
        if (!await ActorMayGrantRolesAsync(actor, model.RoleIds)) return CannotEscalate;

        // Her işlem kendi scope'unda: Blazor Server'da uzun yaşayan bir UserManager/DbContext
        // eski (önbelleğe alınmış) veriyle çalışmasın.
        using var scope = _scopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var user = new AppUser
        {
            UserName = model.UserName.Trim(),
            Email = model.Email,
            FullName = model.FullName.Trim(),
            IsActive = true,
            CreatedAtUtc = _clock.GetUtcNow().UtcDateTime
        };

        var result = await userManager.CreateAsync(user, model.Password);
        if (!result.Succeeded) return ToResult(result);

        var roleNames = await GetRoleNamesAsync(scope, model.RoleIds);
        result = await userManager.AddToRolesAsync(user, roleNames);
        if (!result.Succeeded) return ToResult(result);

        await LogAsync(actor, AuditAction.Created, user.Id, new { user.FullName, user.UserName, user.Email, Roles = roleNames });
        model.Id = user.Id; // ekran aynı kayıtta erişim alanını da atayabilsin
        return OperationResult.Ok();
    }

    public async Task<OperationResult> UpdateAsync(UserEditModel model)
    {
        var actor = await _currentUser.GetAsync();
        if (!await HasAsync(actor, PermissionKeys.UsersManage)) return Denied;
        if (model.Id is not { } id) return OperationResult.Fail("Kullanıcı bulunamadı.");

        using var scope = _scopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return OperationResult.Fail("Kullanıcı bulunamadı.");

        // Sizden daha yetkili bir kullanıcıyı değiştiremez, ona kendinizde olmayan rolleri de atayamazsınız.
        if (id != actor.UserId &&
            (!await ActorMayManageTargetAsync(actor, id) || !await ActorMayGrantRolesAsync(actor, model.RoleIds)))
        {
            return CannotEscalate;
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        var wantedRoles = await GetRoleNamesAsync(scope, model.RoleIds);
        var toAdd = wantedRoles.Except(currentRoles).ToList();
        var toRemove = currentRoles.Except(wantedRoles).ToList();

        // Yönetici kendi rolünü elinden alıp panele erişimini kaybetmesin.
        if (id == actor.UserId && (toAdd.Count > 0 || toRemove.Count > 0))
        {
            return OperationResult.Fail("Kendi rollerinizi değiştiremezsiniz.");
        }

        var before = new { user.FullName, user.UserName, user.Email };
        user.FullName = model.FullName.Trim();
        user.UserName = model.UserName.Trim();
        user.Email = model.Email;

        var result = await userManager.UpdateAsync(user); // doğrulama + normalize (büyük harf) burada
        if (!result.Succeeded) return ToResult(result);

        if (toAdd.Count > 0)
        {
            result = await userManager.AddToRolesAsync(user, toAdd);
            if (!result.Succeeded) return ToResult(result);
        }

        if (toRemove.Count > 0)
        {
            result = await userManager.RemoveFromRolesAsync(user, toRemove);
            if (!result.Succeeded) return ToResult(result);
        }

        await LogAsync(actor, AuditAction.Updated, user.Id, new
        {
            Before = before,
            After = new { user.FullName, user.UserName, user.Email },
            AddedRoles = toAdd,
            RemovedRoles = toRemove
        });
        return OperationResult.Ok();
    }

    public async Task<OperationResult> SetActiveAsync(Guid id, bool isActive)
    {
        var actor = await _currentUser.GetAsync();
        if (!await HasAsync(actor, PermissionKeys.UsersManage)) return Denied;
        if (id == actor.UserId) return OperationResult.Fail("Kendi hesabınızın durumunu değiştiremezsiniz.");

        using var scope = _scopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return OperationResult.Fail("Kullanıcı bulunamadı.");
        // Sizden daha yetkili bir kullanıcıyı pasife alıp dışarıda bırakamazsınız.
        if (!await ActorMayManageTargetAsync(actor, id)) return CannotEscalate;
        if (user.IsActive == isActive) return OperationResult.Ok();

        user.IsActive = isActive;
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded) return ToResult(result);

        if (!isActive)
        {
            // Tüm cihazlardaki oturumları kapat; açık sayfalar en geç 1 dakikada giriş ekranına döner.
            // Güvenlik damgası da yenilenir (çift güvence).
            await _sessions.EndAllForUserAsync(user.Id, SessionEndReason.UserDeactivated, actor.UserName);
            await userManager.UpdateSecurityStampAsync(user);
        }

        await LogAsync(actor, isActive ? AuditAction.Reactivated : AuditAction.Deactivated, user.Id);
        return OperationResult.Ok();
    }

    public async Task<OperationResult> ResetPasswordAsync(Guid id, string newPassword)
    {
        var actor = await _currentUser.GetAsync();
        if (!await HasAsync(actor, PermissionKeys.UsersResetPassword)) return Denied;
        if (string.IsNullOrWhiteSpace(newPassword)) return OperationResult.Fail("Yeni şifre gerekli.");

        using var scope = _scopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return OperationResult.Fail("Kullanıcı bulunamadı.");

        // Sizden daha yetkili bir kullanıcının şifresini sıfırlayıp hesabını ele geçiremezsiniz.
        if (id != actor.UserId && !await ActorMayManageTargetAsync(actor, id)) return CannotEscalate;

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded) return ToResult(result);

        // Şifre sıfırlanınca kilit de kalksın; aksi halde kullanıcı yeni şifreyle de giremez.
        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);

        // Eski şifreyle açık kalmış oturumlar kapansın (yönetici kendi şifresini değiştiriyorsa kendini dışarı atmasın).
        if (actor.UserId != user.Id)
        {
            await _sessions.EndAllForUserAsync(user.Id, SessionEndReason.RevokedByAdmin, actor.UserName);
        }

        await LogAsync(actor, AuditAction.PasswordReset, user.Id); // şifre ASLA loga yazılmaz
        return OperationResult.Ok();
    }

    // ---------------- Yardımcılar ----------------

    private async Task<bool> HasAsync(CurrentUserInfo actor, string permissionKey) =>
        actor.UserId is { } userId && await _permissions.HasPermissionAsync(userId, permissionKey);

    // --- Yetki yükseltme engeli ---
    // Kural: kullanıcı, kendisinde OLMAYAN yetkileri içeren bir rolü atayamaz ve kendisinden
    // daha yetkili bir kullanıcıyı (ör. yöneticiyi) değiştiremez/şifresini sıfırlayamaz.
    // Böylece sadece "users.manage" veya "users.reset-password" olan biri yönetici yapamaz / yöneticiyi ele geçiremez.
    private static readonly OperationResult CannotEscalate =
        OperationResult.Fail("Kendinizde olmayan yetkileri içeren bir rol atayamaz ya da sizden daha yetkili bir kullanıcıyı değiştiremezsiniz.");

    private async Task<bool> ActorCoversAsync(CurrentUserInfo actor, IReadOnlySet<string> required)
    {
        if (required.Count == 0) return true;
        if (actor.UserId is not { } actorId) return false;
        var actorPermissions = await _permissions.GetPermissionsForUserAsync(actorId);
        return required.IsSubsetOf(actorPermissions);
    }

    private async Task<bool> ActorMayGrantRolesAsync(CurrentUserInfo actor, IEnumerable<Guid> roleIds)
    {
        var ids = roleIds.Distinct().ToList();
        if (ids.Count == 0) return true;
        return await ActorCoversAsync(actor, await _permissions.GetPermissionsForRolesAsync(ids));
    }

    private async Task<bool> ActorMayManageTargetAsync(CurrentUserInfo actor, Guid targetUserId) =>
        await ActorCoversAsync(actor, await _permissions.GetPermissionsForUserAsync(targetUserId));

    private async Task RequireAsync(string permissionKey)
    {
        if (!await HasAsync(await _currentUser.GetAsync(), permissionKey))
        {
            throw new UnauthorizedAccessException("Bu işlem için yetkiniz yok.");
        }
    }

    private static async Task<List<string>> GetRoleNamesAsync(IServiceScope scope, IEnumerable<Guid> roleIds)
    {
        var ids = roleIds.Distinct().ToList();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<AppRole>>();
        return await roleManager.Roles.Where(r => ids.Contains(r.Id)).Select(r => r.Name!).ToListAsync();
    }

    private Task LogAsync(CurrentUserInfo actor, AuditAction action, Guid userId, object? details = null) =>
        _audit.LogAsync(new AuditEntry(action, EntityType, userId.ToString(), actor.UserId, actor.UserName, details));

    private static OperationResult ToResult(IdentityResult result) =>
        OperationResult.Fail(result.Errors.Select(e => e.Description).ToArray());
}
