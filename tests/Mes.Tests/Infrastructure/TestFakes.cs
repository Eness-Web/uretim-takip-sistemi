using Mes.Application.Authorization;
using Mes.Application.Common;

namespace Mes.Tests.Infrastructure;

/// <summary>Testlerde yetki sorusuna sabit cevap veren sahte servis.</summary>
internal sealed class FakePermissions : IPermissionService
{
    public bool AllowAll { get; set; } = true;

    public Task<bool> HasPermissionAsync(Guid userId, string permissionKey, CancellationToken ct = default) =>
        Task.FromResult(AllowAll);
}

/// <summary>Testlerde "işlemi yapan kişi" olarak sabit bir kullanıcı.</summary>
internal sealed class FakeCurrentUser(Guid id) : ICurrentUser
{
    public Task<CurrentUserInfo> GetAsync() => Task.FromResult(new CurrentUserInfo(id, "yonetici@example.com"));
}
