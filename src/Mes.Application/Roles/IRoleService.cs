using Mes.Application.Common;

namespace Mes.Application.Roles;

/// <summary>
/// Rol oluşturma ve rollere yetki atama. Okuma "roles.view", yazma "roles.manage" ister.
/// Yetki değişikliği anında geçerli olur: PermissionService her istekte veritabanına sorar.
/// </summary>
public interface IRoleService
{
    Task<IReadOnlyList<RoleListItem>> GetRolesAsync();

    Task<RoleEditModel?> GetForEditAsync(Guid id);

    Task<IReadOnlyList<PermissionItem>> GetPermissionsAsync();

    Task<OperationResult> CreateAsync(RoleEditModel model);

    Task<OperationResult> UpdateAsync(RoleEditModel model);
}
