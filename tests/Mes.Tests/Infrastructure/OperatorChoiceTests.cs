using Mes.Application.Production;
using Mes.Domain.Production;

namespace Mes.Tests.Infrastructure;

/// <summary>Operatör ekranında vardiya + personel seçimi ve personel listesi kuralları.</summary>
public class OperatorChoiceTests
{
    private readonly ProductionTestBed _bed = new();

    private MachineStartModel Start(int shiftId, int personnelId) =>
        new() { ShiftId = shiftId, PersonnelId = personnelId, MachineId = _bed.MachineId, ProductId = _bed.ProductId };

    [Fact]
    public async Task EveryAction_WithoutShiftOrPerson_IsRejected()
    {
        var service = _bed.Operator();
        Assert.False((await service.StartMachineAsync(Start(0, _bed.PersonnelId))).Succeeded);
        Assert.False((await service.StartMachineAsync(Start(_bed.ShiftId, 0))).Succeeded);
        Assert.True((await service.StartMachineAsync(Start(_bed.ShiftId, _bed.PersonnelId))).Succeeded);

        Assert.False((await service.StartDowntimeAsync(new DowntimeStartModel { MachineId = _bed.MachineId, ReasonId = _bed.ReasonId })).Succeeded);
        Assert.True((await service.StartDowntimeAsync(new DowntimeStartModel
            { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId })).Succeeded);

        var open = (await service.GetPanelAsync(_bed.MachineId))!.OpenDowntime!;
        Assert.False((await service.EndDowntimeAsync(new DowntimeEndModel { DowntimeId = open.Id, Cause = "a", Resolution = "b" })).Succeeded);
        Assert.True((await service.EndDowntimeAsync(new DowntimeEndModel
            { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, DowntimeId = open.Id, Cause = "a", Resolution = "b" })).Succeeded);

        Assert.False((await service.CloseShiftAsync(new ClosingModel { MachineId = _bed.MachineId, GoodQuantity = 10 })).Succeeded);
    }

    [Fact]
    public async Task ShiftThatIsNotRunning_IsRejected()
    {
        using var db = _bed.Db.CreateDbContext();
        var evening = db.Shifts.Single(s => s.Name == "Akşam").Id; // test saati 10:00 = Sabah

        var result = await _bed.Operator().StartMachineAsync(Start(evening, _bed.PersonnelId));

        Assert.Contains("Sabah", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task Records_CarryPersonName_AndWrongPersonCanBeCorrected()
    {
        var service = _bed.Operator();
        await _bed.Personnel().SaveAsync(new PersonnelEditModel { FullName = "İkinci Kişi" });
        var second = (await _bed.Personnel().GetAllAsync()).Single(p => p.FullName == "İkinci Kişi").Id;

        await service.StartMachineAsync(Start(_bed.ShiftId, _bed.PersonnelId));
        var start = (await service.GetPanelAsync(_bed.MachineId))!.Start!;
        Assert.Equal("Test Personeli", start.OperatorName);

        var edit = (await service.GetEditAsync(HistoryKind.Start, start.Id))!;
        Assert.Equal(_bed.PersonnelId, edit.PersonnelId);
        edit.PersonnelId = second;
        Assert.True((await service.EditAsync(edit)).Succeeded);
        Assert.Equal("İkinci Kişi", (await service.GetPanelAsync(_bed.MachineId))!.Start!.OperatorName);
    }

    [Fact]
    public async Task InactivePerson_IsNotListed_AndCannotBeUsed()
    {
        Assert.True((await _bed.Personnel().SetActiveAsync(_bed.PersonnelId, false)).Succeeded);

        Assert.Empty((await _bed.Operator().GetPanelAsync(_bed.MachineId))!.Personnel);
        Assert.False((await _bed.Operator().StartMachineAsync(Start(_bed.ShiftId, _bed.PersonnelId))).Succeeded);
    }

    [Fact]
    public async Task Personnel_DuplicateNameAndMissingPermission_AreRejected()
    {
        Assert.False((await _bed.Personnel().SaveAsync(new PersonnelEditModel { FullName = " Test Personeli " })).Succeeded);

        _bed.Permissions.AllowAll = false;
        Assert.False((await _bed.Personnel().SaveAsync(new PersonnelEditModel { FullName = "Yeni" })).Succeeded);
    }

    [Theory]
    [InlineData(432_000, 250_000, 0.5787)]
    [InlineData(432_000, 500_000, 1.0)]
    [InlineData(0, 100, null)]
    public void ClosingPercent_IsNetOverCapacity(int capacity, int net, double? expected)
    {
        var actual = MachineEfficiency.FromClosing(capacity, net);
        if (expected is null) Assert.Null(actual);
        else Assert.Equal(expected.Value, actual!.Value, 4);
    }
}
