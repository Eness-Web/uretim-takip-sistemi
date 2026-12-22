using Mes.Application.Common;

namespace Mes.Application.Users;

/// <summary>
/// Yönetici panelindeki kullanıcı işlemleri. Her yazma işlemi:
/// 1) yapan kişinin yetkisini kontrol eder, 2) audit log yazar.
/// Kullanıcı SİLİNMEZ; pasife alınır.
/// </summary>
public interface IUserService
{
    Task<IReadOnlyList<UserListItem>> GetUsersAsync();

    Task<UserEditModel?> GetForEditAsync(Guid id);

    Task<IReadOnlyList<RoleOption>> GetRolesAsync();

    Task<OperationResult> CreateAsync(UserEditModel model);

    Task<OperationResult> UpdateAsync(UserEditModel model);

    Task<OperationResult> SetActiveAsync(Guid id, bool isActive);

    Task<OperationResult> ResetPasswordAsync(Guid id, string newPassword);
}
