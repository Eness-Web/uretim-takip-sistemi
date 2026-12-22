using Mes.Application.Production;
using Mes.Domain.Production;
using Mes.Infrastructure.Persistence.Seed;

namespace Mes.Tests.Infrastructure;

/// <summary>Verim kuralları: ürüne göre kapasite, 5 makinenin ortalaması, vardiyayı aşan duruş, canlı durum haberi.</summary>
public class EfficiencyRulesTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(ProductionTestBed.Now);

    private readonly ProductionTestBed _bed = new();

    [Theory]
    [InlineData(MachineType.Depalletizing, CountUnit.Piece, 432_000)]
    [InlineData(MachineType.Filling, CountUnit.Piece, 432_000)]
    [InlineData(MachineType.Packing, CountUnit.Case, 18_000)]
    [InlineData(MachineType.Barcode, CountUnit.Case, 18_000)]
    [InlineData(MachineType.Palletizing, CountUnit.Pallet, 180)]
    public void Capacity_IsConvertedToEachMachinesOwnUnit(MachineType type, CountUnit unit, int perShift)
    {
        var product = new Product { IdealRatePerHour = 54_000, PiecesPerCase = 24, CasesPerPallet = 100 };

        Assert.Equal((unit, perShift), ProductionSeeder.CapacityOf(type, product));
    }

    [Fact]
    public async Task SameQuantity_GivesDifferentEfficiency_ForDifferentProduct()
    {
        int slowProductId;
        using (var db = _bed.Db.CreateDbContext())
        {
            var slow = new Product { Code = "P3", Name = "Yavaş Ürün", LineId = _bed.LineId, IdealRatePerHour = 500 };
            db.Products.Add(slow);
            db.SaveChanges();
            db.MachineCapacities.Add(new MachineCapacity { MachineId = _bed.MachineId, ProductId = slow.Id, CapacityPerShift = 4000 });
            db.SaveChanges();
            slowProductId = slow.Id;
        }

        await RunAsync(_bed.MachineId, slowProductId, 3000);

        Assert.Equal(0.75, (await LineAsync()).Machines.Single(m => m.Id == _bed.MachineId).Efficiency!.Value, 3); // 3000 / 4000 (8000 değil)
    }

    [Fact]
    public async Task LineEfficiency_IsAverageOfItsMachines()
    {
        await RunAsync(_bed.MachineId, _bed.ProductId, 4800);     // 4800 / 8000 = %60
        await RunAsync(_bed.PackMachineId, _bed.ProductId, 240);  // 240 / 300 = %80

        Assert.Equal(0.70, (await LineAsync()).Efficiency!.Value, 3);
    }

    [Fact]
    public async Task ChangingCapacityLater_DoesNotChangeClosedShift()
    {
        await RunAsync(_bed.MachineId, _bed.ProductId, 6000);
        using (var db = _bed.Db.CreateDbContext())
        {
            db.MachineCapacities.Single(c => c.MachineId == _bed.MachineId).CapacityPerShift = 16_000;
            db.SaveChanges();
        }

        Assert.Equal(0.75, (await LineAsync()).Machines.Single(m => m.Id == _bed.MachineId).Efficiency!.Value, 3);
        Assert.Equal(0.75, (await _bed.Operator().GetPanelAsync(_bed.MachineId))!.Efficiency!.Value, 3);
    }

    [Fact]
    public async Task DowntimeCrossingShift_IsSharedBetweenShifts()
    {
        // Gece vardiyasında 07:30'da duran makine 08:30'da açıldı; sabah vardiyasına sadece 30 dk yazılır.
        using (var db = _bed.Db.CreateDbContext())
        {
            db.DowntimeRecords.Add(new DowntimeRecord
            {
                MachineId = _bed.MachineId, ReasonId = _bed.ReasonId, OperatorName = "x", ProductionDate = Today,
                ShiftId = db.Shifts.Single(s => s.Name == "Gece").Id,
                StartedAtUtc = new DateTime(2026, 12, 21, 7, 30, 0, DateTimeKind.Utc), EndedAtUtc = new DateTime(2026, 12, 21, 8, 30, 0, DateTimeKind.Utc)
            });
            db.SaveChanges();
        }

        await StartAsync(_bed.MachineId, _bed.ProductId);

        Assert.Equal(1 - 30 / 120.0, (await LineAsync()).Machines.Single(m => m.Id == _bed.MachineId).Efficiency!.Value, 3); // 08:00-10:00
        Assert.Equal(1 - 30 / 120.0, (await _bed.Operator().GetPanelAsync(_bed.MachineId))!.Efficiency!.Value, 3);
    }

    [Fact]
    public async Task MachineFilter_DoesNotChangeOtherMachinesEfficiency()
    {
        var service = _bed.Operator();
        await StartAsync(_bed.MachineId, _bed.ProductId);
        await service.StartDowntimeAsync(new DowntimeStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId });
        _bed.Clock.LocalNowValue = ProductionTestBed.Now.AddMinutes(30);

        using var db = _bed.Db.CreateDbContext();
        var all = await _bed.ReportBuilder().BuildAsync(db, ReportPeriod.WeekOf(Today), null, null);
        var filtered = await _bed.ReportBuilder().BuildAsync(db, ReportPeriod.WeekOf(Today), "T2 Paket", null);

        double? Line(ProductionReport r) => r.Lines.Single(l => l.LineId == _bed.LineId).Efficiency;
        Assert.Equal(0.8, Line(all)!.Value, 3); // 150 dk'nın 30'u duruş
        Assert.Equal(Line(all), Line(filtered));
    }

    [Fact]
    public async Task EveryOperatorStep_NotifiesDashboards_AndStateFollows()
    {
        var notified = 0;
        _bed.Notifier.Changed += () => throw new InvalidOperationException("bozuk pano"); // diğerlerini etkilememeli
        _bed.Notifier.Changed += () => notified++;
        var service = _bed.Operator();
        async Task<MachineState> StateAsync() => (await LineAsync()).Machines.Single(m => m.Id == _bed.MachineId).State;

        Assert.Equal(MachineState.Idle, await StateAsync());
        await StartAsync(_bed.MachineId, _bed.ProductId);
        Assert.Equal((1, MachineState.Running), (notified, await StateAsync()));

        await service.StartDowntimeAsync(new DowntimeStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId });
        Assert.Equal((2, MachineState.Down), (notified, await StateAsync()));

        var open = (await service.GetPanelAsync(_bed.MachineId))!.OpenDowntime!;
        await service.EndDowntimeAsync(new DowntimeEndModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, DowntimeId = open.Id, Cause = "Sensör", Resolution = "Temizlendi" });
        Assert.Equal((3, MachineState.Running), (notified, await StateAsync()));

        await service.CloseShiftAsync(new ClosingModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, GoodQuantity = 100 });
        Assert.Equal((4, MachineState.Closed), (notified, await StateAsync()));

        Assert.False((await service.StartMachineAsync(new MachineStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ProductId = _bed.ProductId })).Succeeded);
        Assert.Equal(4, notified); // reddedilen işlem haber vermez
    }

    private async Task StartAsync(int machineId, int productId) =>
        Assert.True((await _bed.Operator().StartMachineAsync(new MachineStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = machineId, ProductId = productId })).Succeeded);

    private async Task RunAsync(int machineId, int productId, int good)
    {
        await StartAsync(machineId, productId);
        Assert.True((await _bed.Operator().CloseShiftAsync(new ClosingModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = machineId, GoodQuantity = good })).Succeeded);
    }

    private async Task<LineDashboard> LineAsync() =>
        (await _bed.Dashboard().GetDailyAsync(Today)).Lines.Single(l => l.LineId == _bed.LineId);
}
