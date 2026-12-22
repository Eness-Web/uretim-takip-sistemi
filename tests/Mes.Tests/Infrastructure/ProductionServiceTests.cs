using Mes.Application.Authorization;
using Mes.Application.Production;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Production;
using Mes.Infrastructure.Reporting;

namespace Mes.Tests.Infrastructure;

public class ProductionServiceTests
{
    private readonly ProductionTestBed _bed = new();

    private MachineStartModel Start(int? machineId = null, int? productId = null) =>
        new() { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = machineId ?? _bed.MachineId, ProductId = productId ?? _bed.ProductId };

    private ClosingModel Close(int good, int scrap = 0, int? machineId = null) =>
        new() { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = machineId ?? _bed.MachineId, GoodQuantity = good, ScrapQuantity = scrap };

    [Fact]
    public async Task Start_SetsMachineRunning_AndOnlyOncePerShift()
    {
        var service = _bed.Operator();

        Assert.True((await service.StartMachineAsync(Start())).Succeeded);
        Assert.False((await service.StartMachineAsync(Start())).Succeeded); // aynı vardiyada ikinci start yok

        var panel = (await service.GetPanelAsync(_bed.MachineId))!;
        Assert.Equal("Sabah", panel.Shift.Name);
        Assert.Equal(MachineState.Running, panel.State);
        Assert.Equal("Test Ürünü", panel.Start!.ProductName);
        Assert.Equal(1.0, panel.Efficiency!.Value, 3); // duruş yok → %100
    }

    [Fact]
    public async Task Start_ProductFromAnotherLine_IsRejected()
    {
        var result = await _bed.Operator().StartMachineAsync(Start(productId: _bed.OtherLineProductId));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Start_WithoutPermission_IsDenied()
    {
        _bed.Permissions.AllowAll = false;

        var result = await _bed.Operator().StartMachineAsync(Start());

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Close_WithoutStart_IsRejected()
    {
        var result = await _bed.Operator().CloseShiftAsync(Close(6000));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Close_WithOpenDowntime_IsRejected()
    {
        var service = _bed.Operator();
        await service.StartMachineAsync(Start());
        await service.StartDowntimeAsync(new DowntimeStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId });

        var result = await service.CloseShiftAsync(Close(6000));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Close_ComputesEfficiencyFromCapacity_AndUsesMachineUnit()
    {
        var service = _bed.Operator();
        await service.StartMachineAsync(Start(_bed.PackMachineId));

        Assert.True((await service.CloseShiftAsync(Close(240, 3, _bed.PackMachineId))).Succeeded);
        Assert.False((await service.CloseShiftAsync(Close(240, 3, _bed.PackMachineId))).Succeeded); // vardiyada tek kapanış

        var panel = (await service.GetPanelAsync(_bed.PackMachineId))!;
        Assert.Equal(MachineState.Closed, panel.State);
        Assert.Equal(CountUnit.Case, panel.Closing!.Unit);
        Assert.Equal(0.8, panel.Efficiency!.Value, 3); // 240 / 300 koli
    }

    private OperatorService Operator() => _bed.OperatorWith(PermissionKeys.ProductionRecord);

    // Geçmişi düzeltebilen ama silme yetkisi verilmemiş biri (silme rol ekranından ayrı verilir).
    private OperatorService EditorWithoutDelete() => _bed.OperatorWith(PermissionKeys.ProductionRecord, PermissionKeys.ProductionEditPast);

    private OperatorService Engineer() => _bed.OperatorWith(PermissionKeys.ProductionRecord, PermissionKeys.ProductionEditPast, PermissionKeys.ProductionDelete);

    private long ClosingId()
    {
        using var db = _bed.Db.CreateDbContext();
        return db.ProductionRecords.Single().Id;
    }

    [Fact]
    public async Task Cancel_ByOperator_IsDenied_AndRecordStays()
    {
        var service = Operator();
        await service.StartMachineAsync(Start());
        await service.CloseShiftAsync(Close(6000));

        var result = await service.CancelAsync(HistoryKind.Closing, ClosingId());

        Assert.False(result.Succeeded); // operatör silemez, sadece düzeltir
        using var check = _bed.Db.CreateDbContext();
        Assert.False(check.ProductionRecords.Single().IsCancelled);
    }

    [Fact]
    public async Task Cancel_WithoutDeletePermission_IsDenied()
    {
        await Operator().StartMachineAsync(Start());
        await Operator().CloseShiftAsync(Close(6000));

        Assert.False((await EditorWithoutDelete().CancelAsync(HistoryKind.Closing, ClosingId())).Succeeded); // düzeltir ama silemez
    }

    [Fact]
    public async Task Cancel_ByEngineer_MarksCancelled_KeepsRow_AndMachineIsRunningAgain()
    {
        await Operator().StartMachineAsync(Start());
        await Operator().CloseShiftAsync(Close(6000));

        var result = await Engineer().CancelAsync(HistoryKind.Closing, ClosingId());

        Assert.True(result.Succeeded);
        Assert.Equal(MachineState.Running, (await Operator().GetPanelAsync(_bed.MachineId))!.State);
        using var check = _bed.Db.CreateDbContext();
        Assert.Single(check.ProductionRecords); // silinmedi, iptal işaretlendi
        Assert.NotNull(check.ProductionRecords.Single().CancelledAtUtc);
        Assert.Contains(check.AuditLogs, a => a.Action == AuditAction.Cancelled);
    }

    [Fact]
    public async Task Cancel_StartWhileClosingExists_IsRejected()
    {
        await Operator().StartMachineAsync(Start());
        await Operator().CloseShiftAsync(Close(6000));
        long startId;
        using (var db = _bed.Db.CreateDbContext()) startId = db.MachineStarts.Single().Id;

        var result = await Engineer().CancelAsync(HistoryKind.Start, startId);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Edit_ClosingInCurrentShift_ByOperator_UpdatesAndAudits()
    {
        var service = Operator();
        await service.StartMachineAsync(Start());
        await service.CloseShiftAsync(Close(6000, 10));

        var model = (await service.GetEditAsync(HistoryKind.Closing, ClosingId()))!;
        model.GoodQuantity = 6500;
        model.ScrapQuantity = 5;
        var result = await service.EditAsync(model);

        Assert.True(result.Succeeded);
        using var check = _bed.Db.CreateDbContext();
        Assert.Equal(6500, check.ProductionRecords.Single().GoodQuantity);
        Assert.Contains(check.AuditLogs, a => a.Action == AuditAction.Edited);
    }

    [Fact]
    public async Task Edit_RecordOfPreviousShift_ByOperator_IsRejected_ButEngineerCan()
    {
        await Operator().StartMachineAsync(Start());
        await Operator().CloseShiftAsync(Close(6000));
        _bed.Clock.LocalNowValue = ProductionTestBed.Now.AddHours(7); // 17:00 → akşam vardiyası

        var edit = new RecordEditModel { Kind = HistoryKind.Closing, Id = ClosingId(), GoodQuantity = 1, ScrapQuantity = 0 };

        Assert.Null(await Operator().GetEditAsync(HistoryKind.Closing, edit.Id));
        Assert.False((await Operator().EditAsync(edit)).Succeeded);
        Assert.True((await Engineer().EditAsync(edit)).Succeeded);
    }

    [Fact]
    public async Task EndDowntime_WithoutCauseOrResolution_IsRejected()
    {
        var service = Operator();
        await service.StartMachineAsync(Start());
        await service.StartDowntimeAsync(new DowntimeStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId });
        var open = (await service.GetPanelAsync(_bed.MachineId))!.OpenDowntime!;

        Assert.False((await service.EndDowntimeAsync(new DowntimeEndModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, DowntimeId = open.Id, Resolution = "Çözüldü" })).Succeeded);
        Assert.False((await service.EndDowntimeAsync(new DowntimeEndModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, DowntimeId = open.Id, Cause = "Sensör" })).Succeeded);
        Assert.NotNull((await service.GetPanelAsync(_bed.MachineId))!.OpenDowntime); // hâlâ açık
    }

    [Fact]
    public async Task Downtime_CanBeOpenedSeveralTimesInOneShift()
    {
        var service = Operator();
        await service.StartMachineAsync(Start());
        for (var i = 0; i < 2; i++)
        {
            Assert.True((await service.StartDowntimeAsync(new DowntimeStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId })).Succeeded);
            var open = (await service.GetPanelAsync(_bed.MachineId))!.OpenDowntime!;
            Assert.True((await service.EndDowntimeAsync(End(open.Id))).Succeeded);
        }

        Assert.Equal(2, (await service.GetPanelAsync(_bed.MachineId))!.TodayStops);
    }

    [Fact]
    public async Task MachineAccount_SeesOnlyItsOwnMachine()
    {
        _bed.Access.Scope = new AccessScope(false, new HashSet<int>(), new HashSet<int> { _bed.MachineId });
        var service = Operator();

        var tree = await service.GetMachinesAsync();

        var machine = Assert.Single(Assert.Single(tree).Machines);
        Assert.Equal(_bed.MachineId, machine.Id);
        Assert.Null(await service.GetPanelAsync(_bed.PackMachineId));             // aynı hattaki diğer makine görünmez
        Assert.False((await service.StartMachineAsync(Start(_bed.PackMachineId))).Succeeded);
        Assert.Empty(await service.GetHistoryAsync(_bed.PackMachineId));
        Assert.Null(await _bed.Dashboard().GetMachineDetailAsync(_bed.PackMachineId)); // adres çubuğundan da açılmaz
        Assert.NotNull(await _bed.Dashboard().GetMachineDetailAsync(_bed.MachineId));
    }

    [Fact]
    public async Task Dashboard_MachineOnlyScope_HidesLineTotals()
    {
        _bed.Access.Scope = new AccessScope(false, new HashSet<int>(), new HashSet<int> { _bed.MachineId });

        var daily = await _bed.Dashboard().GetDailyAsync(DateOnly.FromDateTime(ProductionTestBed.Now));

        var line = Assert.Single(daily.Lines);
        Assert.Equal(_bed.MachineId, Assert.Single(line.Machines).Id);
        Assert.Equal(0, line.Kpi.TargetQuantity, 3); // hat hedefi/toplamı görünmez
    }

    private DowntimeEndModel End(long id) => new() { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, DowntimeId = id, Cause = "Sensör kirli", Resolution = "Temizlendi" };

    [Fact]
    public async Task Downtime_StartAndEnd_ComputesDuration_AndLowersLiveEfficiency()
    {
        var service = _bed.Operator();
        await service.StartMachineAsync(Start());
        var start = new DowntimeStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId };

        Assert.True((await service.StartDowntimeAsync(start)).Succeeded);
        Assert.False((await service.StartDowntimeAsync(start)).Succeeded); // aynı makinede ikinci açık duruş yok

        var open = (await service.GetPanelAsync(_bed.MachineId))!.OpenDowntime!;
        _bed.Clock.LocalNowValue = ProductionTestBed.Now.AddMinutes(20);
        Assert.True((await service.EndDowntimeAsync(End(open.Id))).Succeeded);

        var panel = (await service.GetPanelAsync(_bed.MachineId))!;
        Assert.Null(panel.OpenDowntime);
        Assert.Equal(20, panel.ShiftDowntimeMinutes, 3);
        // 08:00'den 10:20'ye 140 dk çalışma, 20 dk duruş → 1 - 20/140
        Assert.Equal(1 - 20 / 140.0, panel.Efficiency!.Value, 3);
    }

    [Fact]
    public async Task History_ListsStartDowntimeAndClosing_NewestFirst()
    {
        var service = _bed.Operator();
        await service.StartMachineAsync(Start());
        _bed.Clock.LocalNowValue = ProductionTestBed.Now.AddMinutes(5);
        await service.StartDowntimeAsync(new DowntimeStartModel { ShiftId = _bed.ShiftId, PersonnelId = _bed.PersonnelId, MachineId = _bed.MachineId, ReasonId = _bed.ReasonId });
        var open = (await service.GetPanelAsync(_bed.MachineId))!.OpenDowntime!;
        _bed.Clock.LocalNowValue = ProductionTestBed.Now.AddMinutes(15);
        await service.EndDowntimeAsync(End(open.Id));
        _bed.Clock.LocalNowValue = ProductionTestBed.Now.AddMinutes(30);
        await service.CloseShiftAsync(Close(5000));

        var history = await service.GetHistoryAsync(_bed.MachineId);

        Assert.Equal([HistoryKind.Closing, HistoryKind.Downtime, HistoryKind.Start], history.Select(h => h.Kind));
    }

    [Fact]
    public async Task Report_SumsFillingOutputAndDowntime_ForPeriod()
    {
        using (var db = _bed.Db.CreateDbContext())
        {
            var shiftId = db.Shifts.First().Id;
            var start = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
            ProductionRecord Rec(DateOnly date, int good, int scrap = 0, bool cancelled = false, int? machineId = null) => new()
            {
                LineId = _bed.LineId, MachineId = machineId ?? _bed.MachineId, ProductId = _bed.ProductId, ShiftId = shiftId,
                ProductionDate = date, GoodQuantity = good, ScrapQuantity = scrap, IsCancelled = cancelled, OperatorName = "x"
            };
            db.ProductionRecords.AddRange(
                Rec(new(2026, 12, 15), 900, 100),
                Rec(new(2026, 12, 20), 1100),
                Rec(new(2026, 12, 13), 5000),                          // dönem dışı
                Rec(new(2026, 12, 16), 7000, cancelled: true),         // iptal
                Rec(new(2026, 12, 16), 250, machineId: _bed.PackMachineId)); // koli: hat üretimine eklenmez
            db.DowntimeRecords.Add(new DowntimeRecord { MachineId = _bed.MachineId, ReasonId = _bed.ReasonId, ShiftId = shiftId, ProductionDate = new(2026, 12, 20), StartedAtUtc = start, EndedAtUtc = start.AddMinutes(30), OperatorName = "x" });
            db.SaveChanges();
        }

        using var ctx = _bed.Db.CreateDbContext();
        var report = await _bed.ReportBuilder().BuildAsync(ctx, ReportPeriod.WeekOf(new DateOnly(2026, 12, 20)), null, null);

        Assert.Equal(new DateOnly(2026, 12, 14), report.Period.Start);
        Assert.Equal(2000, report.Total.GoodQuantity);
        Assert.Equal(100, report.Total.ScrapQuantity);
        Assert.Equal(7000, report.Total.TargetQuantity, 3); // 7 gün x günlük 1000
        Assert.Equal(30, report.Total.DowntimeMinutes, 3);
        Assert.Equal("Mekanik arıza", report.Reasons.Single().Reason);

        var pack = report.Lines.Single(l => l.LineId == _bed.LineId).Machines.Single(m => m.Id == _bed.PackMachineId);
        Assert.Equal(250 / 300.0, pack.Efficiency!.Value, 3);
    }

    [Fact]
    public async Task ScheduledReport_IsSentOnce_PerPeriod()
    {
        using (var db = _bed.Db.CreateDbContext())
        {
            var user = new Mes.Infrastructure.Identity.AppUser { Id = Guid.NewGuid(), UserName = "alici", FullName = "Alıcı" };
            db.Users.Add(user);
            db.ReportRecipients.Add(new ReportRecipient { UserId = user.Id, FullName = "Alıcı", Email = "alici@example.com" });
            db.SaveChanges();
        }

        var period = ReportPeriod.WeekOf(new DateOnly(2026, 12, 14));

        Assert.True(await _bed.Mailer().SendScheduledAsync(period));
        Assert.False(await _bed.Mailer().SendScheduledAsync(period));

        var mail = Assert.Single(_bed.Email.Sent);
        Assert.Contains("alici@example.com", mail.To);
        Assert.Contains("Haftalık", mail.Subject);
    }

    [Fact]
    public void Scheduler_DuePeriods_WaitsForSendHourOnMonday()
    {
        var mondayEarly = ReportScheduler.DuePeriods(new DateTime(2026, 12, 21, 5, 59, 0), sendHour: 6).ToList();
        var mondayLate = ReportScheduler.DuePeriods(new DateTime(2026, 12, 21, 6, 0, 0), sendHour: 6).ToList();

        Assert.DoesNotContain(mondayEarly, p => p.Type == ReportPeriodType.Weekly);
        Assert.Contains(mondayLate, p => p.Type == ReportPeriodType.Weekly && p.Start == new DateOnly(2026, 12, 14));
        Assert.Contains(mondayLate, p => p.Type == ReportPeriodType.Monthly && p.Start == new DateOnly(2026, 11, 1));
    }

    [Theory]
    [InlineData(5, 50, 601)]  // 06:00:01'de uyanır
    [InlineData(5, 30, 900)]
    [InlineData(6, 0, 900)]
    [InlineData(23, 55, 900)]
    public void Scheduler_WakesUpExactlyAtSendHour(int hour, int minute, int expectedSeconds) =>
        Assert.Equal(expectedSeconds, ReportScheduler.NextWait(new DateTime(2026, 12, 21, hour, minute, 0), sendHour: 6).TotalSeconds);

    [Fact]
    public void EmailHtml_EncodesUserText()
    {
        var builder = new ReportEmailBuilder(Microsoft.Extensions.Options.Options.Create(new ReportOptions()));
        var report = new ProductionReport(ReportPeriod.WeekOf(new DateOnly(2026, 12, 14)), null,
            KpiCalculator.Calculate(0, 0, 0, 0, 0),
            [new LineReport(1, "<i>Hat</i>", "#fff", KpiCalculator.Calculate(0, 0, 0, 0, 0), null, [], [], [],
                [new ReasonTotal("<script>x</script>", DowntimeCategory.Unplanned, 1, 5)])], [], 1, 1, 1, []);

        var html = builder.BuildHtml(report, "<b>Ad</b>");

        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<b>Ad</b>", html);
        Assert.DoesNotContain("<i>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;", html);
    }
}
