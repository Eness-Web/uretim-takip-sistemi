using ClosedXML.Excel;
using Mes.Application.Authorization;
using Mes.Application.Production;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Production;

namespace Mes.Tests.Infrastructure;

public class ReportExportTests
{
    private static readonly DateOnly From = new(2026, 12, 15);
    private static readonly DateOnly To = new(2026, 12, 21);

    private readonly ProductionTestBed _bed = new();

    public ReportExportTests()
    {
        using var db = _bed.Db.CreateDbContext();
        var shiftId = db.Shifts.First(s => s.Name == "Sabah").Id;
        var at = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        ProductionRecord Rec(DateOnly date, int machineId, int good, int scrap, bool cancelled = false) => new()
        {
            LineId = _bed.LineId, MachineId = machineId, ProductId = _bed.ProductId, ShiftId = shiftId, ProductionDate = date,
            GoodQuantity = good, ScrapQuantity = scrap, OperatorName = "x", CreatedAtUtc = at, IsCancelled = cancelled,
            Unit = machineId == _bed.PackMachineId ? CountUnit.Case : CountUnit.Piece
        };
        db.ProductionRecords.AddRange(
            Rec(new(2026, 12, 20), _bed.MachineId, 4000, 100),
            Rec(new(2026, 12, 20), _bed.PackMachineId, 150, 2),
            Rec(new(2026, 12, 19), _bed.MachineId, 9999, 0, cancelled: true),
            Rec(new(2026, 12, 1), _bed.MachineId, 7777, 0)); // aralık dışı
        db.DowntimeRecords.Add(new DowntimeRecord
        {
            MachineId = _bed.MachineId, ReasonId = _bed.ReasonId, ShiftId = shiftId, ProductionDate = new(2026, 12, 20),
            StartedAtUtc = at, EndedAtUtc = at.AddMinutes(30), OperatorName = "x", Cause = "=1+1", Resolution = "Temizlendi"
        });
        db.SaveChanges();
    }

    private async Task<XLWorkbook> ExportAsync(ReportExportKind kind, string? machine = null)
    {
        var result = await _bed.Exports().ExportAsync(kind, From, To, machine);
        Assert.Null(result.Error);
        return new XLWorkbook(new MemoryStream(result.File!.Content));
    }

    /// <summary>Sayfanın verilen sütunundaki değerler (başlık hariç).</summary>
    private static List<string> Values(XLWorkbook book, string sheet, string column)
    {
        var ws = book.Worksheet(sheet);
        var col = ws.Row(1).CellsUsed().Single(c => c.GetString() == column).Address.ColumnNumber;
        return ws.RowsUsed().Skip(1).Select(r => r.Cell(col).Value.ToString()).ToList();
    }

    [Theory]
    [InlineData(ReportExportKind.Overview, "Makine Özeti,Vardiya Kayıtları,Duruşlar")]
    [InlineData(ReportExportKind.LineEfficiency, "Hat Özeti,Günlük Hat Verimi,Makine Verimi")]
    [InlineData(ReportExportKind.LineDowntimes, "Nedene Göre,Duruşlar")]
    [InlineData(ReportExportKind.EndOfDay, "Gün Sonu,Vardiya Kapanışları")]
    public async Task Export_HasExpectedSheets(ReportExportKind kind, string sheets)
    {
        using var book = await ExportAsync(kind);
        Assert.Equal(sheets.Split(','), book.Worksheets.Select(w => w.Name));
    }

    [Fact]
    public async Task Overview_ExcludesCancelledAndOutOfRange()
    {
        using var book = await ExportAsync(ReportExportKind.Overview);

        Assert.Equal(["4000", "150"], Values(book, "Makine Özeti", "Net Üretim"));
        Assert.Equal(["100", "2"], Values(book, "Makine Özeti", "Fire"));
        Assert.Equal(["adet", "koli"], Values(book, "Makine Özeti", "Birim"));
        Assert.Equal(["0.5", "0.5"], Values(book, "Makine Özeti", "Ortalama Verim").Select(v => v.Replace(',', '.')));
        Assert.Equal(["30"], Values(book, "Duruşlar", "Süre (dk)"));
    }

    [Fact]
    public async Task EndOfDay_LineTotalComesFromOutputMachine()
    {
        using var book = await ExportAsync(ReportExportKind.EndOfDay);
        Assert.Equal(["4000"], Values(book, "Gün Sonu", "Üretim (adet)"));
        Assert.Equal(["1000"], Values(book, "Gün Sonu", "Hedef (adet)"));
    }

    [Fact]
    public async Task UserText_IsNeverWrittenAsFormula()
    {
        using var book = await ExportAsync(ReportExportKind.LineDowntimes);
        var cell = book.Worksheet("Duruşlar").CellsUsed().Single(c => c.GetString() == "=1+1");
        Assert.False(cell.HasFormula);
    }

    [Fact]
    public async Task MachineFilter_NarrowsMachineRows()
    {
        using var book = await ExportAsync(ReportExportKind.Overview, "T2 Paket");
        Assert.Equal(["T2 Paket"], Values(book, "Makine Özeti", "Makine"));
        Assert.Equal(["Bu aralıkta kayıt yok."], Values(book, "Duruşlar", "Tarih"));
    }

    [Fact]
    public async Task MachineOnlyScope_SeesOwnMachine_AndNoLineTotals()
    {
        _bed.Access.Scope = new AccessScope(false, new HashSet<int>(), new HashSet<int> { _bed.PackMachineId });

        using var overview = await ExportAsync(ReportExportKind.Overview);
        using var endOfDay = await ExportAsync(ReportExportKind.EndOfDay);

        Assert.Equal(["T2 Paket"], Values(overview, "Vardiya Kayıtları", "Makine"));
        Assert.Equal(["Bu aralıkta kayıt yok."], Values(endOfDay, "Gün Sonu", "Tarih"));
    }

    [Fact]
    public async Task WithoutReportsPermission_IsDenied()
    {
        var guard = new PermissionGuard(new OnlyPermissions(PermissionKeys.ProductionView), new FakeCurrentUser(_bed.OperatorId));
        var exports = new ReportExportService(_bed.Db, guard, new ProductionStats(_bed.Clock), _bed.Access, _bed.Clock);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => exports.ExportAsync(ReportExportKind.Overview, From, To));
    }

    [Fact]
    public async Task InvalidRange_ReturnsError()
    {
        var exports = _bed.Exports();
        Assert.NotNull((await exports.ExportAsync(ReportExportKind.Overview, To, From)).Error);
        Assert.NotNull((await exports.ExportAsync(ReportExportKind.Overview, From, To.AddDays(1))).Error);
        Assert.NotNull((await exports.ExportAsync(ReportExportKind.Overview, To.AddDays(-366), To)).Error);
    }

    [Fact]
    public async Task ScreenReport_GroupsMachinesByName_AndFilters()
    {
        using var db = _bed.Db.CreateDbContext();
        var report = await _bed.ReportBuilder().BuildAsync(db, ReportPeriod.WeekOf(new DateOnly(2026, 12, 20)), "T2 Paket", null);

        Assert.Equal(["T1 Dolum", "T2 Paket"], report.MachineNames.Select(m => m.Name)); // filtre listesi eksilmez
        Assert.Equal(["T2 Paket"], report.Lines.SelectMany(l => l.Machines).Select(m => m.Name));
        Assert.Empty(report.Reasons);
    }
}
