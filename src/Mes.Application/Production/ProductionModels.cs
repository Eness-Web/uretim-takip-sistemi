using System.ComponentModel.DataAnnotations;
using Mes.Domain.Production;

namespace Mes.Application.Production;

// ---- Ortak seçenek listeleri ----
public sealed record LineOption(int Id, string Name, string Color);
/// <param name="CapacityPerShift">Seçili makinenin bu üründe vardiya kapasitesi; girilmemişse null.</param>
public sealed record ProductOption(int Id, string Code, string Name, int PiecesPerCase, int? CapacityPerShift, CountUnit Unit);
public sealed record MachineOption(int Id, string Name, MachineType Type);
public sealed record ReasonOption(int Id, string Name, DowntimeCategory Category);
public sealed record LineMachines(LineOption Line, IReadOnlyList<MachineOption> Machines);

public sealed record ShiftOption(int Id, string Name, TimeOnly Start, TimeOnly End);
public sealed record PersonOption(int Id, string Name);
public sealed record ShiftInfo(int Id, string Name, TimeOnly Start, TimeOnly End, DateOnly ProductionDate);

// ---- Operatör ekranı (makine bazlı: Start / Duruş / Kapanış / Geçmiş) ----
public sealed record OpenDowntimeItem(
    long Id, int MachineId, string MachineName, string ReasonName, DateTime StartedAtLocal, double Minutes, string OperatorName, string? Note);

public sealed record MachineStartItem(long Id, string ProductName, DateTime StartedAtLocal, string OperatorName, string? Note);

public sealed record ClosingItem(long Id, string ProductName, int Good, int Scrap, CountUnit Unit, DateTime CreatedAtLocal, string OperatorName, bool CanEdit);

/// <summary>Yeni bitmiş, başlatılmış ama kapanışı girilmemiş vardiya: kapanışı <see cref="Until"/> saatine kadar girilebilir.</summary>
public sealed record LateClosingInfo(ShiftInfo Shift, string ProductName, CountUnit Unit, int? CapacityPerShift, DateTime Until);

/// <summary>Bir makinenin o anki vardiyadaki tüm bilgisi: operatör ana ekranı bundan çizilir.</summary>
public sealed record OperatorPanel(
    int MachineId,
    string MachineName,
    MachineType MachineType,
    LineOption Line,
    ShiftInfo Shift,
    MachineState State,
    CountUnit Unit,
    MachineStartItem? Start,
    OpenDowntimeItem? OpenDowntime,
    ClosingItem? Closing,
    int TodayStarts,
    int TodayStops,
    int TodayClosings,
    double ShiftDowntimeMinutes,
    int? CapacityPerShift,
    double? Efficiency,
    IReadOnlyList<ProductOption> Products,
    IReadOnlyList<ReasonOption> Reasons,
    IReadOnlyList<ShiftOption> Shifts,
    IReadOnlyList<PersonOption> Personnel,
    LateClosingInfo? LateClosing);

public enum HistoryKind
{
    Start,
    Downtime,
    Closing
}

/// <param name="CanEdit">Düzeltilebilir mi: içinde bulunulan vardiyanın kaydı ya da kullanıcıda production.edit-past (hat mühendisi) var.</param>
/// <param name="CanDelete">İptal edilebilir mi: sadece production.delete (sistem yöneticisi) yetkisiyle.</param>
public sealed record HistoryEntry(
    long Id, HistoryKind Kind, DateTime AtLocal, string ShiftName, string Title, string? Detail, string OperatorName, bool IsCancelled,
    bool CanEdit = false, bool CanDelete = false);

/// <summary>Operatör ekranındaki her işlemde zorunlu seçim: vardiya ve işlemi yapan personel.</summary>
public abstract class OperatorActionModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Vardiya seçin.")]
    public int ShiftId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Operatör seçin.")]
    public int PersonnelId { get; set; }
}

public sealed class MachineStartModel : OperatorActionModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Makine seçin.")]
    public int MachineId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Ürün seçin.")]
    public int ProductId { get; set; }

    [StringLength(500, ErrorMessage = "Not en fazla 500 karakter olabilir.")]
    public string? Note { get; set; }
}

public sealed class ClosingModel : OperatorActionModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Makine seçin.")]
    public int MachineId { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "Net üretim 0 ile 10.000.000 arasında olmalı.")]
    public int GoodQuantity { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "Fire 0 ile 10.000.000 arasında olmalı.")]
    public int ScrapQuantity { get; set; }
}

/// <summary>Duruşu kapatma: arıza sebebi ve çözüm zorunlu.</summary>
public sealed class DowntimeEndModel : OperatorActionModel
{
    public long DowntimeId { get; set; }

    [Required(ErrorMessage = "Arıza sebebini yazın.")]
    [StringLength(500, ErrorMessage = "Arıza sebebi en fazla 500 karakter olabilir.")]
    public string? Cause { get; set; }

    [Required(ErrorMessage = "Çözümü yazın.")]
    [StringLength(500, ErrorMessage = "Çözüm en fazla 500 karakter olabilir.")]
    public string? Resolution { get; set; }
}

/// <summary>
/// Bir kaydı düzeltme formu. Kind hangi alanların kullanılacağını belirler:
/// Start → ProductId, Note · Downtime → ReasonId, Note (bitmişse Cause, Resolution) · Closing → GoodQuantity, ScrapQuantity.
/// </summary>
public sealed class RecordEditModel
{
    public HistoryKind Kind { get; set; }
    public long Id { get; set; }
    public bool DowntimeEnded { get; set; }

    /// <summary>Kaydı yapan personel; 0 ise değiştirilmez (personel seçimi gelmeden önceki kayıtlar).</summary>
    public int PersonnelId { get; set; }

    public int ProductId { get; set; }
    public int ReasonId { get; set; }

    [StringLength(500, ErrorMessage = "Not en fazla 500 karakter olabilir.")]
    public string? Note { get; set; }

    [StringLength(500, ErrorMessage = "Arıza sebebi en fazla 500 karakter olabilir.")]
    public string? Cause { get; set; }

    [StringLength(500, ErrorMessage = "Çözüm en fazla 500 karakter olabilir.")]
    public string? Resolution { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "Net üretim 0 ile 10.000.000 arasında olmalı.")]
    public int GoodQuantity { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "Fire 0 ile 10.000.000 arasında olmalı.")]
    public int ScrapQuantity { get; set; }
}

public sealed class DowntimeStartModel : OperatorActionModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Makine seçin.")]
    public int MachineId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Duruş nedeni seçin.")]
    public int ReasonId { get; set; }

    [StringLength(500, ErrorMessage = "Not en fazla 500 karakter olabilir.")]
    public string? Note { get; set; }
}

// ---- Panolar ----
public sealed record MachineStatus(
    int Id, string Name, MachineType Type, MachineState State, double? Efficiency, string? ProductName, string? CurrentReason,
    double DowntimeMinutes, int DowntimeCount);

public sealed record DayEfficiency(DateOnly Date, double? Efficiency);

public sealed record LineDashboard(
    int LineId, string Name, string Color, double? Efficiency, LineKpi Kpi, IReadOnlyList<MachineStatus> Machines,
    IReadOnlyList<DayEfficiency> Week);

public sealed record DailyDashboard(DateOnly Date, bool IsToday, DateTime GeneratedAtLocal, IReadOnlyList<LineDashboard> Lines);

/// <summary>Hat detay penceresi: seçili gün ve önceki 6 gün, her gün için makine kartları.</summary>
public sealed record LineDayRow(DateOnly Date, double? Efficiency, LineKpi Kpi, IReadOnlyList<MachineStatus> Machines);

public sealed record LineWeekDetail(int LineId, string Name, string Color, DateOnly Date, IReadOnlyList<LineDayRow> Days);

public sealed record DayPoint(DateOnly Date, int Good, double Target, double? Attainment);

public sealed record ReasonTotal(string Reason, DowntimeCategory Category, int Count, double Minutes);

public sealed record DowntimeItem(
    long Id, string MachineName, string Reason, DateTime StartedAtLocal, DateTime? EndedAtLocal,
    double Minutes, string OperatorName, string? Note, string? Resolution, string? ShiftName = null);

public sealed record MachineDetail(
    int Id, string Name, MachineType Type, string LineName, string LineColor, int LineId,
    MachineState State, double? TodayEfficiency, int TodayCount, double TodayMinutes, int Last30Count, double Last30Minutes,
    IReadOnlyList<ReasonTotal> Reasons, IReadOnlyList<DowntimeItem> Records);

// ---- Raporlar ----
public sealed record ProductTotal(string Code, string Name, int Good, int Scrap);

public sealed record MachineReportRow(
    int Id, string Name, MachineType Type, double? Efficiency, int Net, CountUnit? Unit, int DowntimeCount, double DowntimeMinutes,
    string? TopReason = null, double TopReasonMinutes = 0);

public sealed record LineReport(
    int LineId, string Name, string Color, LineKpi Kpi, double? Efficiency, IReadOnlyList<DayPoint> Days,
    IReadOnlyList<ProductTotal> Products, IReadOnlyList<MachineReportRow> Machines, IReadOnlyList<ReasonTotal> Reasons);

/// <summary>Rapor filtresi: aynı addaki makineler (ör. her hattın "Makine 1"i) birlikte seçilir.</summary>
public sealed record MachineNameCount(string Name, int Count);

public sealed record ProductionReport(
    ReportPeriod Period,
    string? MachineName,
    LineKpi Total,
    IReadOnlyList<LineReport> Lines,
    IReadOnlyList<ReasonTotal> Reasons,
    int DowntimeCount,
    int MachinesWithDowntime,
    int MachineCount,
    IReadOnlyList<MachineNameCount> MachineNames);

// ---- Yönetim (hedefler, plan, alıcılar) ----
public sealed record LineTarget(int LineId, string LineName, string Color, int? TargetQuantity);

public sealed record PlanItem(
    int Id, int LineId, string LineName, string Color, PlanKind Kind, int WeekNumber, string ProductName, int PlannedQuantity,
    int CapacityPerShift, DateOnly StartDate, DateOnly EndDate);

/// <summary>Üretim planı satırı ekleme/düzenleme. Id boşsa yeni satır.</summary>
public sealed class PlanEditModel
{
    public int? Id { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Hat seçin.")]
    public int LineId { get; set; }

    public PlanKind Kind { get; set; } = PlanKind.Weekly;

    /// <summary>Haftalık satır için: planın ayı ve haftası.</summary>
    public int Year { get; set; }
    public int Month { get; set; }

    [Range(1, 4, ErrorMessage = "Hafta 1 ile 4 arasında olmalı.")]
    public int WeekNumber { get; set; } = 1;

    /// <summary>Günlük satır için: planlanan gün.</summary>
    public DateOnly? Day { get; set; }

    [Range(1, 100_000_000, ErrorMessage = "Planlanan miktar 1 ile 100.000.000 arasında olmalı.")]
    public int? PlannedQuantity { get; set; }

    [Required(ErrorMessage = "Ürün adı zorunlu")]
    [StringLength(100)]
    public string ProductName { get; set; } = string.Empty;

    [Range(0, 100_000_000, ErrorMessage = "Kapasite 0 ile 100.000.000 arasında olmalı.")]
    public int CapacityPerShift { get; set; }
}

/// <param name="User">Bağlı kullanıcının bugünkü rolü ve alanı. Null ise bu adrese rapor gitmez (kullanıcı yok, pasif ya da yetkisi alınmış).</param>
public sealed record RecipientItem(
    int Id, string FullName, string Email, bool ReceivesWeekly, bool ReceivesMonthly, bool IsActive, RecipientUser? User);

/// <summary>Rapor alabilecek kullanıcı: reports.view yetkisi ve en az bir erişim alanı olan.</summary>
public sealed record RecipientUser(Guid Id, string FullName, string RoleName, string? Email, string ScopeText);

public sealed class RecipientEditModel
{
    public int? Id { get; set; }

    /// <summary>Raporu kimin yetkisiyle alacağı.</summary>
    public Guid UserId { get; set; }

    [Required(ErrorMessage = "E-posta gerekli.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    public bool ReceivesWeekly { get; set; } = true;
    public bool ReceivesMonthly { get; set; } = true;
}

public sealed record DispatchItem(DateTime SentAtLocal, ReportPeriodType Type, DateOnly PeriodStart, int RecipientCount, bool IsManual);

// ---- Kapasiteler ----
public sealed record CapacityItem(int Id, int MachineId, string MachineName, MachineType MachineType, int LineId, string LineName, string Color,
    int ProductId, string ProductName, int CapacityPerShift, CountUnit Unit, int PiecesPerCase, int CasesPerPallet);

public sealed class CapacityEditModel
{
    public int Id { get; set; }

    [Range(1, 100_000_000, ErrorMessage = "Kapasite 1 ile 100.000.000 arasında olmalı.")]
    public int CapacityPerShift { get; set; }

    public CountUnit Unit { get; set; }
}

// ---- Tanklar ----
public sealed record TankItem(int Id, string Name, GasType Gas, int CapacityKg, int CurrentKg, decimal PressureBar, double FillRatio,
    DateTime UpdatedAtLocal, string UpdatedByName);

public sealed class TankEditModel
{
    public int Id { get; set; }

    [Range(1, 10_000_000, ErrorMessage = "Kapasite 1 ile 10.000.000 KG arasında olmalı.")]
    public int CapacityKg { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "Miktar negatif olamaz.")]
    public int CurrentKg { get; set; }

    [Range(typeof(decimal), "0", "500", ErrorMessage = "Basınç 0 ile 500 bar arasında olmalı.")]
    public decimal PressureBar { get; set; }
}
