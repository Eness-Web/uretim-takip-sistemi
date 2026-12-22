using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Domain.Authorization;

namespace Mes.Tests.Infrastructure;

/// <summary>Testlerde yetki sorusuna sabit cevap veren sahte servis.</summary>
internal sealed class FakePermissions : IPermissionService
{
    public bool AllowAll { get; set; } = true;

    /// <summary>Belirli bir kullanıcının yetki kümesini elle ayarlamak için (yoksa AllowAll uygulanır).</summary>
    public Dictionary<Guid, HashSet<string>> UserPermissions { get; } = new();

    /// <summary>Belirli bir rolün yetki kümesini elle ayarlamak için.</summary>
    public Dictionary<Guid, HashSet<string>> RolePermissions { get; } = new();

    public Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken ct = default) =>
        Task.FromResult(UserPermissions.TryGetValue(userId, out var set) ? set.Contains(permissionKey) : AllowAll);

    public Task<IReadOnlySet<string>> GetPermissionsForUserAsync(Guid userId, CancellationToken ct = default)
    {
        if (UserPermissions.TryGetValue(userId, out var set))
            return Task.FromResult<IReadOnlySet<string>>(set);

        return Task.FromResult<IReadOnlySet<string>>(AllowAll ? PermissionKeys.All.ToHashSet() : new HashSet<string>());
    }

    public Task<IReadOnlySet<string>> GetPermissionsForRolesAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken ct = default)
    {
        var result = new HashSet<string>();
        foreach (var id in roleIds)
            if (RolePermissions.TryGetValue(id, out var set))
                result.UnionWith(set);

        return Task.FromResult<IReadOnlySet<string>>(result);
    }
}

/// <summary>Testlerde "işlemi yapan kişi" olarak sabit bir kullanıcı.</summary>
internal sealed class FakeCurrentUser(Guid id) : ICurrentUser
{
    public Task<CurrentUserInfo> GetAsync() => Task.FromResult(new CurrentUserInfo(id, "yonetici@example.com"));
}
