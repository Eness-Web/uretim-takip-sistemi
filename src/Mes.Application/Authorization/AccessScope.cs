namespace Mes.Application.Authorization;

/// <summary>
/// Bir kullanıcının görebildiği üretim alanı (hesaplanmış hâli).
/// Kural: hat toplamı (hat verimi, hat KPI'ı) sadece hattın tamamına erişen görür;
/// sadece makineye erişen kişi o makinenin verisini görür, yanındaki makineleri görmez.
/// </summary>
public sealed class AccessScope
{
    public static readonly AccessScope None = new(false, new HashSet<int>(), new HashSet<int>());
    public static readonly AccessScope PlantWide = new(true, new HashSet<int>(), new HashSet<int>());

    public AccessScope(bool isPlantWide, IReadOnlySet<int> lineIds, IReadOnlySet<int> machineIds)
    {
        IsPlantWide = isPlantWide;
        LineIds = lineIds;
        MachineIds = machineIds;
    }

    public bool IsPlantWide { get; }

    /// <summary>Tamamına erişilen hatlar.</summary>
    public IReadOnlySet<int> LineIds { get; }

    /// <summary>Tek tek erişilen makineler (hattın tamamı verilmeden).</summary>
    public IReadOnlySet<int> MachineIds { get; }

    public bool IsEmpty => !IsPlantWide && LineIds.Count == 0 && MachineIds.Count == 0;

    /// <summary>Hattın tamamı (hat toplamları dahil) görülebilir mi?</summary>
    public bool CanSeeLine(int lineId) => IsPlantWide || LineIds.Contains(lineId);

    public bool CanSeeMachine(int machineId, int lineId) => CanSeeLine(lineId) || MachineIds.Contains(machineId);

    /// <summary>Hiçbir hattın tamamına erişimi yok, sadece tek tek makineler (ör. makine operatörü).</summary>
    public bool IsMachineOnly => !IsPlantWide && LineIds.Count == 0 && MachineIds.Count > 0;
}

/// <summary>Kullanıcı düzenleme ekranındaki "Erişim alanı" formu.</summary>
public sealed class UserAccessModel
{
    public bool PlantWide { get; set; }

    public List<int> LineIds { get; set; } = [];

    public List<int> MachineIds { get; set; } = [];
}

public interface IUserAccessService
{
    /// <summary>Giriş yapmış kullanıcının erişim alanı. Giriş yoksa None.</summary>
    Task<AccessScope> GetCurrentAsync();

    Task<AccessScope> GetAsync(Guid userId);

    /// <summary>Düzenleme formu için (users.view).</summary>
    Task<UserAccessModel> GetModelAsync(Guid userId);

    /// <summary>Erişim alanını değiştirir (users.manage), denetim kaydına yazar.</summary>
    Task<Common.OperationResult> SaveAsync(Guid userId, UserAccessModel model);
}
