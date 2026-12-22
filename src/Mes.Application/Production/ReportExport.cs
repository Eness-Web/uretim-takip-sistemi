namespace Mes.Application.Production;

/// <summary>İndirilebilen Excel raporları.</summary>
public enum ReportExportKind
{
    Overview,
    LineEfficiency,
    LineDowntimes,
    EndOfDay
}

public sealed record ReportFile(string FileName, byte[] Content);

/// <summary>Dosya ya da kullanıcıya gösterilecek hata (ör. geçersiz tarih aralığı).</summary>
public sealed record ReportExportResult(ReportFile? File, string? Error);

/// <summary>Seçilen tarih aralığını Excel dosyası olarak verir. Yetki: reports.view; veri erişim alanına süzülür.</summary>
public interface IReportExportService
{
    /// <param name="machineName">Verilirse makine satırları bu addaki makinelere daralır; hat toplamları değişmez.</param>
    Task<ReportExportResult> ExportAsync(ReportExportKind kind, DateOnly from, DateOnly to, string? machineName = null);
}

/// <summary>Ekranın ve servisin ortak kuralları: rapor adları ve tarih aralığı kontrolü.</summary>
public static class ReportExport
{
    public const int MaxDays = 366;

    public static string Title(ReportExportKind kind) => kind switch
    {
        ReportExportKind.Overview => "Genel Görünüm",
        ReportExportKind.LineEfficiency => "Hat Verimliliği",
        ReportExportKind.LineDowntimes => "Hat Duruşları",
        ReportExportKind.EndOfDay => "Gün Sonu",
        _ => kind.ToString()
    };

    /// <returns>Aralık geçersizse hata metni, geçerliyse null.</returns>
    public static string? Validate(DateOnly from, DateOnly to, DateOnly today)
    {
        if (from > to) return "Başlangıç tarihi bitişten sonra olamaz.";
        if (to > today) return "Bitiş tarihi bugünden sonra olamaz.";
        return to.DayNumber - from.DayNumber >= MaxDays ? "En fazla 1 yıllık aralık seçilebilir." : null;
    }
}
