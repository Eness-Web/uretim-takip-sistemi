using Mes.Application.Common;
using Mes.Domain.Production;

namespace Mes.Application.Production;

/// <summary>
/// Operatör ekranı (makine bazlı): Start, Duruş, Kapanış, Geçmiş. Yetki: production.record.
/// Her işlem fabrikanın o anki vardiyasına yazılır.
/// </summary>
public interface IOperatorService
{
    Task<IReadOnlyList<LineMachines>> GetMachinesAsync();

    /// <summary>Makine yoksa ya da o an vardiya yoksa null.</summary>
    Task<OperatorPanel?> GetPanelAsync(int machineId);

    Task<OperationResult> StartMachineAsync(MachineStartModel model);

    Task<OperationResult> StartDowntimeAsync(DowntimeStartModel model);

    /// <summary>Duruşu kapatır. Arıza sebebi ve çözüm zorunlu.</summary>
    Task<OperationResult> EndDowntimeAsync(DowntimeEndModel model);

    Task<OperationResult> CloseShiftAsync(ClosingModel model);

    /// <summary>Düzeltme formunu doldurmak için kaydın mevcut değerleri. Düzeltme hakkı yoksa null.</summary>
    Task<RecordEditModel?> GetEditAsync(HistoryKind kind, long id);

    /// <summary>
    /// Kaydı düzeltir (silmez). Operatör sadece içinde bulunduğu vardiyanın kaydını düzeltebilir;
    /// production.edit-past yetkisi olan (hat mühendisi) geçmiş kayıtları da düzeltebilir. Eski/yeni değer denetim kaydına yazılır.
    /// </summary>
    Task<OperationResult> EditAsync(RecordEditModel model);

    /// <summary>Kaydı iptal eder (veritabanından silinmez). Sadece production.delete yetkisiyle (sistem yöneticisi).</summary>
    Task<OperationResult> CancelAsync(HistoryKind kind, long id);

    /// <summary>Makinenin son günlerdeki start, duruş ve kapanış kayıtları (yeniden eskiye).</summary>
    Task<IReadOnlyList<HistoryEntry>> GetHistoryAsync(int machineId, int days = 7);
}

/// <summary>Üretim panoları (günlük verim, hat ve makine detayı). Yetki: production.view.</summary>
public interface IProductionDashboardService
{
    Task<DailyDashboard> GetDailyAsync(DateOnly date);

    Task<LineWeekDetail?> GetLineWeekAsync(int lineId, DateOnly date);

    Task<MachineDetail?> GetMachineDetailAsync(int machineId);

    /// <summary>Kenar menüdeki hat → makine ağacı.</summary>
    Task<IReadOnlyList<LineMachines>> GetTreeAsync();
}

/// <summary>Dönemsel üretim raporu (ekranda ve e-postada aynı veri). Yetki: reports.view.</summary>
public interface IProductionReportService
{
    /// <param name="machineName">Verilirse sadece bu addaki makineler (ör. her hattın "Makine 1"i).</param>
    /// <param name="lineIds">Boşsa tüm aktif hatlar (e-posta alıcısının hat filtresi için).</param>
    Task<ProductionReport> BuildAsync(ReportPeriod period, string? machineName = null, IReadOnlyCollection<int>? lineIds = null);
}

/// <summary>Aylık hedefler, üretim planı ve rapor alıcıları. Yetki: production.manage.</summary>
public interface IProductionSettingsService
{
    Task<IReadOnlyList<LineTarget>> GetTargetsAsync(int year, int month);

    Task<OperationResult> SaveTargetsAsync(int year, int month, IReadOnlyDictionary<int, int?> targets);

    /// <summary>Verilen ayın plan satırları.</summary>
    Task<IReadOnlyList<PlanItem>> GetPlanAsync(int year, int month);

    /// <summary>Id boşsa ekler, doluysa günceller. Hattın ay toplamı aylık hedefi aşarsa kabul etmez.</summary>
    Task<OperationResult> SavePlanItemAsync(PlanEditModel model);

    Task<OperationResult> DeletePlanItemAsync(int id);

    Task<IReadOnlyList<RecipientItem>> GetRecipientsAsync();

    /// <summary>Alıcı yapılabilecek kullanıcılar (rapor yetkisi ve erişim alanı olanlar).</summary>
    Task<IReadOnlyList<RecipientUser>> GetRecipientUsersAsync();

    Task<OperationResult> SaveRecipientAsync(RecipientEditModel model);

    Task<OperationResult> SetRecipientActiveAsync(int id, bool isActive);

    /// <summary>Rapor alıcısını kalıcı siler (alıcı bir kullanıcı değildir; audit log'a yazılır).</summary>
    Task<OperationResult> DeleteRecipientAsync(int id);

    Task<IReadOnlyList<LineOption>> GetLinesAsync();

    Task<IReadOnlyList<DispatchItem>> GetRecentDispatchesAsync(int count = 10);
}

/// <summary>Makine × ürün vardiya kapasiteleri. Görüntüleme: production.view, düzenleme: capacities.manage.</summary>
public interface ICapacityService
{
    Task<IReadOnlyList<CapacityItem>> GetAllAsync();

    Task<OperationResult> SaveAsync(CapacityEditModel model);
}

/// <summary>Gaz tankları. Görüntüleme: tanks.view, güncelleme: tanks.manage.</summary>
public interface ITankService
{
    Task<IReadOnlyList<TankItem>> GetAllAsync();

    Task<OperationResult> UpdateAsync(TankEditModel model);
}
