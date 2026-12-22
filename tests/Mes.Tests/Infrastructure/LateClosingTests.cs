using Mes.Application.Production;
using Mes.Domain.Authorization;
using Mes.Domain.Production;

namespace Mes.Tests.Infrastructure;

/// <summary>Biten vardiyanın kapanışı 1 saat daha girilebilir; start ve duruş girilemez.</summary>
public class LateClosingTests
{
    private readonly ProductionTestBed _bed = new();
    private readonly int _morning;

    public LateClosingTests() => _morning = _bed.ShiftId; // test saati 10:00 = Sabah

    private async Task StartMorningAsync() => Assert.True((await _bed.Operator().StartMachineAsync(new MachineStartModel
        { ShiftId = _morning, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ProductId = _bed.ProductId })).Succeeded);

    private Task<Mes.Application.Common.OperationResult> CloseMorningAsync(int good = 4000) => _bed.Operator().CloseShiftAsync(new ClosingModel
        { ShiftId = _morning, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, GoodQuantity = good });

    private void At(int hour, int minute) => _bed.Clock.LocalNowValue = ProductionTestBed.Now.Date.AddHours(hour).AddMinutes(minute);

    [Fact]
    public async Task WithinOneHour_ClosingIsWrittenToThePreviousShift()
    {
        await StartMorningAsync();
        At(16, 59);
        var late = (await _bed.Operator().GetPanelAsync(_bed.MachineId))!.LateClosing!;
        Assert.Equal(_morning, late.Shift.Id);
        Assert.Equal(8000, late.CapacityPerShift);
        Assert.Equal(17, late.Until.Hour);

        Assert.True((await CloseMorningAsync()).Succeeded);

        using var db = _bed.Db.CreateDbContext();
        var record = Assert.Single(db.ProductionRecords);
        Assert.Equal((_morning, DateOnly.FromDateTime(ProductionTestBed.Now)), (record.ShiftId, record.ProductionDate));
        Assert.Null((await _bed.Operator().GetPanelAsync(_bed.MachineId))!.LateClosing);
        Assert.False((await CloseMorningAsync()).Succeeded); // ikinci kapanış yok
    }

    [Fact]
    public async Task AfterOneHour_IsRejected()
    {
        await StartMorningAsync();
        At(17, 0);
        Assert.Null((await _bed.Operator().GetPanelAsync(_bed.MachineId))!.LateClosing);
        Assert.False((await CloseMorningAsync()).Succeeded);
    }

    [Fact]
    public async Task NightShift_ClosedInTheMorning_AndEveningClosedAfterMidnight_KeepTheirDay()
    {
        At(20, 0);
        var evening = _bed.ShiftId;
        Assert.True((await _bed.Operator().StartMachineAsync(new MachineStartModel
            { ShiftId = evening, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ProductId = _bed.ProductId })).Succeeded);

        At(24, 30); // ertesi gün 00:30
        Assert.True((await _bed.Operator().CloseShiftAsync(new ClosingModel
            { ShiftId = evening, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, GoodQuantity = 10 })).Succeeded);

        using var db = _bed.Db.CreateDbContext();
        Assert.Equal(DateOnly.FromDateTime(ProductionTestBed.Now), db.ProductionRecords.Single().ProductionDate);
    }

    [Fact]
    public async Task LateHour_DoesNotAllowStartOrDowntimeOnTheEndedShift()
    {
        At(16, 10);
        var service = _bed.Operator();
        Assert.False((await service.StartMachineAsync(new MachineStartModel
            { ShiftId = _morning, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ProductId = _bed.ProductId })).Succeeded);
        Assert.False((await service.StartDowntimeAsync(new DowntimeStartModel
            { ShiftId = _morning, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId })).Succeeded);
        Assert.False((await CloseMorningAsync()).Succeeded); // start yoksa geç kapanış da yok
    }

    [Fact]
    public async Task Operator_CanCorrectLateClosing_OnlyWithinTheHour()
    {
        await StartMorningAsync();
        At(16, 20);
        await CloseMorningAsync(400);
        var service = _bed.OperatorWith(PermissionKeys.ProductionRecord);
        long id;
        using (var db = _bed.Db.CreateDbContext()) id = db.ProductionRecords.Single().Id;

        var edit = (await service.GetEditAsync(HistoryKind.Closing, id))!;
        edit.GoodQuantity = 4000;
        Assert.True((await service.EditAsync(edit)).Succeeded);

        At(17, 1);
        Assert.False((await service.EditAsync(edit)).Succeeded);
    }
}
