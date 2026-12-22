using System.ComponentModel.DataAnnotations;
using Mes.Application.Common;

namespace Mes.Application.Production;

public sealed record PersonnelItem(int Id, string FullName, bool IsActive);

public sealed class PersonnelEditModel
{
    /// <summary>Boşsa yeni personel.</summary>
    public int? Id { get; set; }

    [Required(ErrorMessage = "Ad soyad gerekli.")]
    [StringLength(100, ErrorMessage = "Ad soyad en fazla 100 karakter olabilir.")]
    public string FullName { get; set; } = string.Empty;
}

/// <summary>Operatör ekranında seçilen personel listesinin yönetimi. Yetki: production.manage. Personel silinmez, pasife alınır.</summary>
public interface IPersonnelService
{
    Task<IReadOnlyList<PersonnelItem>> GetAllAsync();

    Task<OperationResult> SaveAsync(PersonnelEditModel model);

    Task<OperationResult> SetActiveAsync(int id, bool isActive);
}
