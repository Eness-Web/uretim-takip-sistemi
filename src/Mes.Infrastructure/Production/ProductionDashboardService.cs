using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Production;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Production;

internal sealed class ProductionDashboardService : IProductionDashboardService
{
    private const int WeekDays = 7;
    private const int MachineHistoryDays = 30;

    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly IPlantClock _clock;
    private readonly ProductionStats _stats;
    private readonly IUserAccessService _access;

    public ProductionDashboardService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, IPlantClock clock, ProductionStats stats,
        IUserAccessService access)
    {
        _access = access;
        _dbFactory = dbFactory;
        _guard = guard;
        _clock = clock;
        _stats = stats;
    }

    public async Task<DailyDashboard> GetDailyAsync(DateOnly date)
    {
        await _guard.RequireAsync(PermissionKeys.ProductionView);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var from = date.AddDays(-(WeekDays - 1));
        var data = await _stats.LoadAsync(db, from, date, scope: await _access.GetCurrentAsync());

        var lines = data.Lines.Select(line =>
        {
            var machines = line.Machines.Select(m => (Machine: m, Day: _stats.Machine(data, m, date))).ToList();
            var week = Enumerable.Range(0, WeekDays).Select(i => from.AddDays(i))
                .Select(d => new DayEfficiency(d, ProductionStats.LineEfficiency(line.Machines.Select(m => _stats.Machine(data, m, d)))))
                .ToList();

            return new LineDashboard(line.Id, line.Name, line.Color,
                ProductionStats.LineEfficiency(machines.Select(x => x.Day)),
                ProductionStats.Kpi(data.Days.Where(d => d.LineId == line.Id && d.Date == date)),
                machines.Select(x => ProductionStats.Status(x.Machine, x.Day)).ToList(),
                week);
        }).ToList();

        return new DailyDashboard(date, date == _clock.Today, _clock.ToLocal(data.NowUtc), lines);
    }

    public async Task<LineWeekDetail?> GetLineWeekAsync(int lineId, DateOnly date)
    {
        await _guard.RequireAsync(PermissionKeys.ProductionView);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var data = await _stats.LoadAsync(db, date.AddDays(-(WeekDays - 1)), date, [lineId], scope: await _access.GetCurrentAsync());
        var line = data.Lines.FirstOrDefault();
        if (line is null)
        {
            return null;
        }

        var rows = new List<LineDayRow>();
        for (var day = date; day > date.AddDays(-WeekDays); day = day.AddDays(-1))
        {
            var machines = line.Machines.Select(m => (Machine: m, Day: _stats.Machine(data, m, day))).ToList();
            if (machines.All(x => x.Day.State == MachineState.Idle && x.Day.DowntimeCount == 0))
            {
                continue; // veri olmayan günü gösterme
            }

            rows.Add(new LineDayRow(day, ProductionStats.LineEfficiency(machines.Select(x => x.Day)),
                ProductionStats.Kpi(data.Days.Where(d => d.LineId == line.Id && d.Date == day)),
                machines.Select(x => ProductionStats.Status(x.Machine, x.Day)).ToList()));
        }

        return new LineWeekDetail(line.Id, line.Name, line.Color, date, rows);
    }

    public async Task<MachineDetail?> GetMachineDetailAsync(int machineId)
    {
        await _guard.RequireAsync(PermissionKeys.ProductionView);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var machine = await db.Machines.AsNoTracking().Include(m => m.Line).FirstOrDefaultAsync(m => m.Id == machineId);
        var scope = await _access.GetCurrentAsync();
        if (machine is null || !scope.CanSeeMachine(machine.Id, machine.LineId))
        {
            // Erişim alanı dışındaki makine "yok" gibi davranır: adres çubuğuna Id yazmak işe yaramaz.
            return null;
        }

        var today = _clock.Today;
        var from = today.AddDays(-(MachineHistoryDays - 1));
        var records = await db.DowntimeRecords.AsNoTracking().Include(d => d.Machine).Include(d => d.Reason)
            .Where(d => d.MachineId == machineId && !d.IsCancelled && (d.ProductionDate >= from || d.EndedAtUtc == null))
            .ToListAsync();
        var shiftNames = await db.Shifts.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);

        var data = await _stats.LoadAsync(db, today, today, [machine.LineId], scope: scope);
        var tracked = data.Lines.SelectMany(l => l.Machines).FirstOrDefault(m => m.Id == machineId);
        var todayStat = tracked is null ? null : _stats.Machine(data, tracked, today);

        var now = _clock.UtcNow;
        var todays = records.Where(d => d.ProductionDate == today).ToList();
        return new MachineDetail(
            machine.Id, machine.Name, machine.Type, machine.Line.Name, machine.Line.Color, machine.LineId,
            todayStat?.State ?? (records.Any(d => d.IsOpen) ? MachineState.Down : MachineState.Idle),
            todayStat?.Efficiency,
            todays.Count, todays.Sum(d => d.DurationMinutes(now)),
            records.Count, records.Sum(d => d.DurationMinutes(now)),
            ProductionStats.Reasons(records, now),
            _stats.Items(records, now, shiftNames));
    }

    public async Task<IReadOnlyList<LineMachines>> GetTreeAsync()
    {
        await _guard.RequireAsync(PermissionKeys.ProductionView);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await OperatorService.LoadTreeAsync(db, await _access.GetCurrentAsync());
    }
}
