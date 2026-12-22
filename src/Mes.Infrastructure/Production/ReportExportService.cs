using ClosedXML.Excel;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Production;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Mes.Infrastructure.Production.ExcelSheets;

namespace Mes.Infrastructure.Production;

/// <summary>
/// Tarih aralığının Excel raporları. Sayılar panoyla aynı motordan (<see cref="ProductionStats"/>) gelir,
/// böylece ekran ve Excel farklı sonuç göstermez.
/// </summary>
internal sealed class ReportExportService : IReportExportService
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly ProductionStats _stats;
    private readonly IUserAccessService _access;
    private readonly IPlantClock _clock;

    public ReportExportService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, ProductionStats stats,
        IUserAccessService access, IPlantClock clock)
    {
        _dbFactory = dbFactory;
        _guard = guard;
        _stats = stats;
        _access = access;
        _clock = clock;
    }

    private sealed record LineDay(DateOnly Date, string Line, double? Efficiency, int Good, int Scrap, double Target,
        int DowntimeCount, double DowntimeMinutes);

    private sealed record MachineDayRow(DateOnly Date, ProductionLine Line, Machine Machine, ProductionStats.MachineDay Stat, int Scrap);

    private sealed record ShiftRow(DateOnly Date, string Line, string Machine, string Shift, MachineStart? Start, ProductionRecord? Closing,
        int DowntimeCount, double DowntimeMinutes);

    public async Task<ReportExportResult> ExportAsync(ReportExportKind kind, DateOnly from, DateOnly to, string? machineName = null)
    {
        await _guard.RequireAsync(PermissionKeys.ReportsView);
        if (!Enum.IsDefined(kind)) return new(null, "Bilinmeyen rapor.");
        if (ReportExport.Validate(from, to, _clock.Today) is { } error) return new(null, error);

        var scope = await _access.GetCurrentAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var data = await _stats.LoadAsync(db, from, to, scope: scope);

        using var book = new XLWorkbook();
        switch (kind)
        {
            case ReportExportKind.Overview:
                var overviewDays = MachineDays(data, from, to, machineName);
                AddMachineSummary(book, "Makine Özeti", overviewDays);
                AddShiftRows(book, "Vardiya Kayıtları", ShiftRows(data, machineName));
                AddDowntimes(book, data, machineName);
                break;
            case ReportExportKind.LineEfficiency:
                var all = MachineDays(data, from, to, null);
                var lineDays = LineDays(data, all, scope);
                AddLineSummary(book, lineDays);
                AddLineDays(book, "Günlük Hat Verimi", lineDays);
                AddMachineSummary(book, "Makine Verimi", all.Where(r => Matches(r.Machine, machineName)).ToList());
                break;
            case ReportExportKind.LineDowntimes:
                AddReasonSummary(book, data, machineName);
                AddDowntimes(book, data, machineName);
                break;
            case ReportExportKind.EndOfDay:
                AddLineDays(book, "Gün Sonu", LineDays(data, MachineDays(data, from, to, null), scope));
                AddShiftRows(book, "Vardiya Kapanışları", ShiftRows(data, machineName));
                break;
        }

        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return new(new ReportFile($"{FileSlug(kind)}_{from:yyyy-MM-dd}_{to:yyyy-MM-dd}.xlsx", stream.ToArray()), null);
    }

    private static string FileSlug(ReportExportKind kind) => kind switch
    {
        ReportExportKind.Overview => "genel-gorunum",
        ReportExportKind.LineEfficiency => "hat-verimliligi",
        ReportExportKind.LineDowntimes => "hat-duruslari",
        _ => "gun-sonu"
    };

    private static bool Matches(Machine machine, string? machineName) => machineName is null || machine.Name == machineName;

    // ---- Satırların hazırlanması ----

    /// <summary>Her makinenin kaydı olan her günü.</summary>
    private List<MachineDayRow> MachineDays(ProductionStats.RangeData data, DateOnly from, DateOnly to, string? machineName)
    {
        var records = data.Records.ToLookup(r => r.ProductionDate);
        var starts = data.Starts.ToLookup(s => s.ProductionDate);
        var downtimes = data.Downtimes.ToLookup(d => d.ProductionDate);
        var rows = new List<MachineDayRow>();

        for (var day = from; day <= to; day = day.AddDays(1))
        {
            // Motor her makine için listeleri baştan tarar; uzun aralıkta yavaşlamasın diye ona sadece o günü veriyoruz.
            var slice = new ProductionStats.RangeData
            {
                Lines = data.Lines, Shifts = data.Shifts, Records = records[day].ToList(), Starts = starts[day].ToList(),
                Downtimes = downtimes[day].ToList(), OpenDowntimes = data.OpenDowntimes,
                DowntimesByMachine = data.DowntimesByMachine, Capacities = data.Capacities,
                Days = [], NowUtc = data.NowUtc
            };

            foreach (var line in data.Lines)
            {
                foreach (var machine in line.Machines.Where(m => Matches(m, machineName)))
                {
                    var closings = slice.Records.Where(r => r.MachineId == machine.Id).ToList();
                    if (closings.Count == 0 && slice.Starts.All(s => s.MachineId != machine.Id) && slice.Downtimes.All(d => d.MachineId != machine.Id))
                    {
                        continue;
                    }

                    rows.Add(new MachineDayRow(day, line, machine, _stats.Machine(slice, machine, day), closings.Sum(r => r.ScrapQuantity)));
                }
            }
        }

        return rows;
    }

    /// <summary>Hat toplamları: sadece hattın tamamını görebilen kullanıcıya, kaydı olan günler için.</summary>
    private static List<LineDay> LineDays(ProductionStats.RangeData data, List<MachineDayRow> machineDays, AccessScope scope)
    {
        var byDay = machineDays.ToLookup(r => (r.Line.Id, r.Date));
        return (from day in data.Days
                let line = data.Lines.First(l => l.Id == day.LineId)
                let machines = byDay[(day.LineId, day.Date)].Select(r => r.Stat).ToList()
                where machines.Count > 0 && scope.CanSeeLine(day.LineId)
                orderby day.Date, line.SortOrder
                select new LineDay(day.Date, line.Name, ProductionStats.LineEfficiency(machines), day.Good, day.Scrap, day.Target,
                    machines.Sum(m => m.DowntimeCount), day.DowntimeMinutes)).ToList();
    }

    /// <summary>Makine + gün + vardiya başına bir satır (start, kapanış ya da duruş varsa).</summary>
    private static List<ShiftRow> ShiftRows(ProductionStats.RangeData data, string? machineName)
    {
        var starts = data.Starts.ToLookup(s => (s.MachineId, s.ProductionDate, s.ShiftId));
        var closings = data.Records.ToLookup(r => (r.MachineId, r.ProductionDate, r.ShiftId));
        var downtimes = data.Downtimes.ToLookup(d => (d.MachineId, d.ProductionDate, d.ShiftId));
        var machines = data.Lines.SelectMany(l => l.Machines.Where(m => Matches(m, machineName)).Select(m => (Line: l, Machine: m)))
            .ToDictionary(x => x.Machine.Id);
        var shifts = data.Shifts.ToDictionary(s => s.Id);

        return starts.Select(g => g.Key).Union(closings.Select(g => g.Key)).Union(downtimes.Select(g => g.Key))
            .Where(k => machines.ContainsKey(k.MachineId))
            .OrderBy(k => k.ProductionDate)
            .ThenBy(k => machines[k.MachineId].Line.SortOrder)
            .ThenBy(k => machines[k.MachineId].Machine.SortOrder)
            .ThenBy(k => shifts[k.ShiftId].SortOrder)
            .Select(k => new ShiftRow(k.ProductionDate, machines[k.MachineId].Line.Name, machines[k.MachineId].Machine.Name, shifts[k.ShiftId].Name,
                starts[k].FirstOrDefault(), closings[k].FirstOrDefault(), downtimes[k].Count(), downtimes[k].Sum(d => d.DurationMinutes(data.NowUtc))))
            .ToList();
    }

    // ---- Sayfalar ----

    private static void AddMachineSummary(XLWorkbook book, string name, List<MachineDayRow> days)
    {
        var rows = days.GroupBy(d => d.Machine.Id).Select(g => g.ToList())
            .OrderBy(g => g[0].Line.SortOrder).ThenBy(g => g[0].Machine.SortOrder).ToList();
        Add(book, name, rows,
            new("Hat", g => g[0].Line.Name),
            new("Makine", g => g[0].Machine.Name),
            new("Kayıtlı Gün", g => g.Count, Number),
            new("Ortalama Verim", g => g.Average(d => d.Stat.Efficiency), Percent),
            new("Net Üretim", g => g.Sum(d => d.Stat.Net), Number),
            new("Fire", g => g.Sum(d => d.Scrap), Number),
            new("Birim", g => Unit(g.Select(d => d.Stat.Unit).FirstOrDefault(u => u is not null))),
            new("Duruş Sayısı", g => g.Sum(d => d.Stat.DowntimeCount), Number),
            new("Duruş (dk)", g => g.Sum(d => d.Stat.DowntimeMinutes), ExcelSheets.Decimal));
    }

    private static void AddLineSummary(XLWorkbook book, List<LineDay> days)
    {
        var rows = days.GroupBy(d => d.Line).ToList();
        Add(book, "Hat Özeti", rows,
            new("Hat", g => g.Key),
            new("Kayıtlı Gün", g => g.Count(), Number),
            new("Ortalama Verim", g => g.Average(d => d.Efficiency), Percent),
            new("Üretim (adet)", g => g.Sum(d => d.Good), Number),
            new("Hedef (adet)", g => g.Sum(d => d.Target), Number),
            new("Hedef Gerçekleşme", g => Ratio(g.Sum(d => d.Good), g.Sum(d => d.Target)), Percent),
            new("Fire (adet)", g => g.Sum(d => d.Scrap), Number),
            new("Duruş Sayısı", g => g.Sum(d => d.DowntimeCount), Number),
            new("Duruş (dk)", g => g.Sum(d => d.DowntimeMinutes), ExcelSheets.Decimal));
    }

    private static void AddLineDays(XLWorkbook book, string name, List<LineDay> days) =>
        Add(book, name, days,
            new("Tarih", d => d.Date, Date),
            new("Hat", d => d.Line),
            new("Verim", d => d.Efficiency, Percent),
            new("Üretim (adet)", d => d.Good, Number),
            new("Hedef (adet)", d => d.Target, Number),
            new("Hedef Gerçekleşme", d => Ratio(d.Good, d.Target), Percent),
            new("Fire (adet)", d => d.Scrap, Number),
            new("Duruş Sayısı", d => d.DowntimeCount, Number),
            new("Duruş (dk)", d => d.DowntimeMinutes, ExcelSheets.Decimal));

    private void AddShiftRows(XLWorkbook book, string name, List<ShiftRow> rows) =>
        Add(book, name, rows,
            new("Tarih", r => r.Date, Date),
            new("Hat", r => r.Line),
            new("Makine", r => r.Machine),
            new("Vardiya", r => r.Shift),
            new("Ürün", r => r.Closing?.Product.Name ?? r.Start?.Product.Name),
            new("Başlatma", r => Local(r.Start?.StartedAtUtc), ExcelSheets.DateTime),
            new("Kapanış", r => Local(r.Closing?.CreatedAtUtc), ExcelSheets.DateTime),
            new("Durum", r => r.Closing is not null ? "Kapandı" : "Kapanış yok"),
            new("Net Üretim", r => r.Closing?.GoodQuantity, Number),
            new("Fire", r => r.Closing?.ScrapQuantity, Number),
            new("Birim", r => Unit(r.Closing?.Unit)),
            new("Duruş Sayısı", r => r.DowntimeCount, Number),
            new("Duruş (dk)", r => r.DowntimeMinutes, ExcelSheets.Decimal),
            new("Operatör", r => r.Closing?.OperatorName ?? r.Start?.OperatorName),
            new("Not", r => r.Start?.Note));

    private void AddDowntimes(XLWorkbook book, ProductionStats.RangeData data, string? machineName)
    {
        var lines = data.Lines.ToDictionary(l => l.Id, l => l.Name);
        var shifts = data.Shifts.ToDictionary(s => s.Id, s => s.Name);
        var rows = data.Downtimes.Where(d => Matches(d.Machine, machineName)).OrderBy(d => d.StartedAtUtc).ToList();
        Add(book, "Duruşlar", rows,
            new("Tarih", d => d.ProductionDate, Date),
            new("Hat", d => lines[d.Machine.LineId]),
            new("Makine", d => d.Machine.Name),
            new("Vardiya", d => shifts.GetValueOrDefault(d.ShiftId)),
            new("Neden", d => d.Reason.Name),
            new("Tür", d => Category(d.Reason.Category)),
            new("Başlangıç", d => Local(d.StartedAtUtc), ExcelSheets.DateTime),
            new("Bitiş", d => Local(d.EndedAtUtc), ExcelSheets.DateTime),
            new("Süre (dk)", d => d.DurationMinutes(data.NowUtc), ExcelSheets.Decimal),
            new("Durum", d => d.IsOpen ? "Sürüyor" : "Bitti"),
            new("Arıza Sebebi", d => d.Cause),
            new("Çözüm", d => d.Resolution),
            new("Not", d => d.Note),
            new("Operatör", d => d.OperatorName));
    }

    private static void AddReasonSummary(XLWorkbook book, ProductionStats.RangeData data, string? machineName)
    {
        var lines = data.Lines.ToDictionary(l => l.Id);
        var rows = data.Downtimes.Where(d => Matches(d.Machine, machineName))
            .GroupBy(d => (d.Machine.LineId, d.Reason.Name, d.Reason.Category))
            .Select(g => (Line: lines[g.Key.LineId], g.Key.Name, g.Key.Category, Count: g.Count(), Minutes: g.Sum(d => d.DurationMinutes(data.NowUtc))))
            .OrderBy(r => r.Line.SortOrder).ThenByDescending(r => r.Minutes)
            .ToList();
        Add(book, "Nedene Göre", rows,
            new("Hat", r => r.Line.Name),
            new("Neden", r => r.Name),
            new("Tür", r => Category(r.Category)),
            new("Duruş Sayısı", r => r.Count, Number),
            new("Toplam (dk)", r => r.Minutes, ExcelSheets.Decimal),
            new("Ortalama (dk)", r => r.Minutes / r.Count, ExcelSheets.Decimal));
    }

    private DateTime? Local(DateTime? utc) => utc is { } value ? _clock.ToLocal(value) : null;

    private static double? Ratio(double value, double target) => target > 0 ? value / target : null;

    private static string Category(DowntimeCategory category) => category == DowntimeCategory.Planned ? "Planlı" : "Plansız";

    private static string? Unit(CountUnit? unit) => unit switch
    {
        null => null,
        CountUnit.Case => "koli",
        CountUnit.Pallet => "palet",
        _ => "adet"
    };
}
