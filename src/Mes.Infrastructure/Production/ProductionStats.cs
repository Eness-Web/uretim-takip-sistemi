using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Production;
using Mes.Domain.Production;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Production;

/// <summary>
/// Pano ve raporun ortak hesap motoru: bir tarih aralığındaki start, kapanış, duruş ve hedefleri yükler;
/// hat + gün ve makine + gün bazında toplar. Kurallar tek yerde olsun diye ayrı sınıf (pano ile e-posta aynı sayıyı göstersin).
/// Hattın üretimi = dolum makinesinin kapanışı (diğer makineler koli/palet sayar, toplanmaz).
/// </summary>
internal sealed class ProductionStats
{
    private readonly IPlantClock _clock;

    public ProductionStats(IPlantClock clock) => _clock = clock;

    public sealed record DayStat(int LineId, DateOnly Date, int Good, int Scrap, double Target, double DowntimeMinutes, double PlannedMinutes);

    public sealed record MachineDay(
        int MachineId, DateOnly Date, MachineState State, double? Efficiency, double DowntimeMinutes, int DowntimeCount,
        string? ProductName, string? CurrentReason, int Net, CountUnit? Unit);

    public sealed class RangeData
    {
        public required List<ProductionLine> Lines { get; init; }
        public required List<Shift> Shifts { get; init; }
        public required List<ProductionRecord> Records { get; init; }
        public required List<MachineStart> Starts { get; init; }
        public required List<DowntimeRecord> Downtimes { get; init; }
        public required List<DowntimeRecord> OpenDowntimes { get; init; }

        /// <summary>
        /// Verim için: aralığa değen bütün duruşlar, makineye göre. <see cref="Downtimes"/>'tan farkı: makine adı filtresinden
        /// etkilenmez ve önceki günden süren duruşları da içerir.
        /// </summary>
        public required ILookup<int, DowntimeRecord> DowntimesByMachine { get; init; }
        public required Dictionary<(int MachineId, int ProductId), MachineCapacity> Capacities { get; init; }
        public required List<DayStat> Days { get; init; }
        public required DateTime NowUtc { get; init; }

        /// <summary>Hattın üretimini sayan kayıtlar (dolum makinesi).</summary>
        public IEnumerable<ProductionRecord> OutputRecords => Records.Where(r => r.Machine.Type == MachineType.Filling);
    }

    /// <param name="scope">Verilirse sonuç kullanıcının erişim alanına daraltılır (null = hepsi; ör. zamanlanmış e-posta raporu).</param>
    /// <param name="machineName">Verilirse duruşlar sadece bu addaki makinelerden sayılır (üretim hat seviyesinde kalır).</param>
    public async Task<RangeData> LoadAsync(MesDbContext db, DateOnly from, DateOnly to,
        IReadOnlyCollection<int>? lineIds = null, string? machineName = null, AccessScope? scope = null)
    {
        var lines = await db.Lines.AsNoTracking().Include(l => l.Machines.Where(m => m.IsActive).OrderBy(m => m.SortOrder))
            .Where(l => l.IsActive && (lineIds == null || lineIds.Count == 0 || lineIds.Contains(l.Id)))
            .OrderBy(l => l.SortOrder).ToListAsync();
        var ids = lines.Select(l => l.Id).ToList();

        var shifts = await db.Shifts.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();

        var records = await db.ProductionRecords.AsNoTracking().Include(r => r.Product).Include(r => r.Machine)
            .Where(r => ids.Contains(r.LineId) && !r.IsCancelled && r.ProductionDate >= from && r.ProductionDate <= to)
            .ToListAsync();

        var starts = await db.MachineStarts.AsNoTracking().Include(s => s.Product)
            .Where(s => ids.Contains(s.Machine.LineId) && !s.IsCancelled && s.ProductionDate >= from && s.ProductionDate <= to)
            .ToListAsync();

        var allDowntimes = await db.DowntimeRecords.AsNoTracking().Include(d => d.Machine).Include(d => d.Reason)
            .Where(d => ids.Contains(d.Machine.LineId) && !d.IsCancelled && d.ProductionDate >= from && d.ProductionDate <= to)
            .ToListAsync();

        var open = await db.DowntimeRecords.AsNoTracking().Include(d => d.Machine).Include(d => d.Reason)
            .Where(d => ids.Contains(d.Machine.LineId) && !d.IsCancelled && d.EndedAtUtc == null)
            .ToListAsync();

        var fromUtc = _clock.ToUtc(from.ToDateTime(TimeOnly.MinValue));
        var toUtc = _clock.ToUtc(to.AddDays(2).ToDateTime(TimeOnly.MinValue)); // son günün vardiyası ertesi güne taşabilir
        var overlapping = await db.DowntimeRecords.AsNoTracking()
            .Where(d => ids.Contains(d.Machine.LineId) && !d.IsCancelled && d.StartedAtUtc < toUtc && (d.EndedAtUtc == null || d.EndedAtUtc > fromUtc))
            .ToListAsync();

        var capacities = await db.MachineCapacities.AsNoTracking()
            .Where(c => ids.Contains(c.Machine.LineId))
            .ToDictionaryAsync(c => (c.MachineId, c.ProductId));

        var targets = await db.MonthlyTargets.AsNoTracking()
            .Where(t => ids.Contains(t.LineId)
                        && (t.Year * 100 + t.Month) >= (from.Year * 100 + from.Month)
                        && (t.Year * 100 + t.Month) <= (to.Year * 100 + to.Month))
            .ToListAsync();

        var nowUtc = _clock.UtcNow;
        var localNow = _clock.ToLocal(nowUtc);
        var fullDay = ShiftSchedule.FullDayMinutes(shifts);
        var downtimes = allDowntimes.Where(d => machineName == null || d.Machine.Name == machineName).ToList();

        var days = new List<DayStat>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var planned = ShiftSchedule.PlannedMinutesUntil(shifts, day, localNow);
            foreach (var line in lines)
            {
                var dayRecords = records.Where(r => r.LineId == line.Id && r.ProductionDate == day && r.Machine.Type == MachineType.Filling).ToList();
                var monthly = targets.FirstOrDefault(t => t.LineId == line.Id && t.Year == day.Year && t.Month == day.Month);
                var target = monthly is null || fullDay <= 0 ? 0 : monthly.DailyTarget * planned / fullDay;
                var downtime = downtimes.Where(d => d.Machine.LineId == line.Id && d.ProductionDate == day).Sum(d => d.DurationMinutes(nowUtc));

                days.Add(new DayStat(line.Id, day, dayRecords.Sum(r => r.GoodQuantity), dayRecords.Sum(r => r.ScrapQuantity),
                    target, downtime, planned));
            }
        }

        var data = new RangeData
        {
            Lines = lines, Shifts = shifts, Records = records, Starts = starts, Downtimes = downtimes, OpenDowntimes = open,
            DowntimesByMachine = overlapping.ToLookup(d => d.MachineId), Capacities = capacities, Days = days, NowUtc = nowUtc
        };
        return scope is null ? data : Restrict(data, scope);
    }

    /// <summary>
    /// Veriyi kullanıcının erişim alanına daraltır: görünmeyen makineler ve kayıtları çıkar,
    /// hattın tamamına erişimi olmayan kişi hat toplamlarını (Days: hat üretimi, hedef) göremez.
    /// </summary>
    private static RangeData Restrict(RangeData data, AccessScope scope)
    {
        if (scope.IsPlantWide)
        {
            return data;
        }

        foreach (var line in data.Lines)
        {
            line.Machines = line.Machines.Where(m => scope.CanSeeMachine(m.Id, line.Id)).ToList();
        }

        var lines = data.Lines.Where(l => l.Machines.Count > 0 || scope.CanSeeLine(l.Id)).ToList();
        var visible = lines.SelectMany(l => l.Machines).Select(m => m.Id).ToHashSet();

        return new RangeData
        {
            Lines = lines,
            Shifts = data.Shifts,
            Records = data.Records.Where(r => visible.Contains(r.MachineId)).ToList(),
            Starts = data.Starts.Where(s => visible.Contains(s.MachineId)).ToList(),
            Downtimes = data.Downtimes.Where(d => visible.Contains(d.MachineId)).ToList(),
            OpenDowntimes = data.OpenDowntimes.Where(d => visible.Contains(d.MachineId)).ToList(),
            DowntimesByMachine = data.DowntimesByMachine.Where(g => visible.Contains(g.Key)).SelectMany(g => g).ToLookup(d => d.MachineId),
            Capacities = data.Capacities.Where(c => visible.Contains(c.Key.MachineId)).ToDictionary(c => c.Key, c => c.Value),
            Days = data.Days.Where(d => scope.CanSeeLine(d.LineId)).ToList(),
            NowUtc = data.NowUtc
        };
    }

    /// <summary>
    /// Bir makinenin bir günkü durumu ve verimi. Gün verimi = başlamış vardiyaların verimlerinin süre ağırlıklı ortalaması.
    /// Vardiya verimi <see cref="MachineEfficiency"/> kuralıyla: kapanış varsa net / kapasite, yoksa duruş payı düşülür.
    /// Kapasite, operatörün o vardiyada seçtiği ürüne göredir; kapanışta kaydın içinde saklanan değer kullanılır.
    /// </summary>
    public MachineDay Machine(RangeData data, Machine machine, DateOnly day)
    {
        var localNow = _clock.ToLocal(data.NowUtc);
        double weighted = 0, weight = 0;
        bool anyClosed = false, anyStarted = false, hasCurrent = false;
        var current = MachineState.Idle;
        string? product = null;
        CountUnit? unit = null;
        var net = 0;

        var dayDowntimes = data.Downtimes.Where(d => d.MachineId == machine.Id && d.ProductionDate == day).ToList();
        var open = data.OpenDowntimes.FirstOrDefault(d => d.MachineId == machine.Id);

        foreach (var shift in data.Shifts)
        {
            var shiftStart = day.ToDateTime(shift.Start);
            if (localNow <= shiftStart)
            {
                continue;
            }

            var duration = shift.DurationMinutes;
            var elapsed = Math.Min(duration, (localNow - shiftStart).TotalMinutes);
            var isCurrent = elapsed < duration;
            var start = data.Starts.FirstOrDefault(s => s.MachineId == machine.Id && s.ProductionDate == day && s.ShiftId == shift.Id);
            var closing = data.Records.FirstOrDefault(r => r.MachineId == machine.Id && r.ProductionDate == day && r.ShiftId == shift.Id);
            var productId = start?.ProductId ?? closing?.ProductId;
            var capacity = closing is { CapacityPerShift: > 0 } ? closing.CapacityPerShift
                : productId is { } pid && data.Capacities.TryGetValue((machine.Id, pid), out var cap) ? cap.CapacityPerShift : 0;
            var shiftStartUtc = _clock.ToUtc(shiftStart);
            var shiftEndUtc = _clock.ToUtc(shiftStart.AddMinutes(duration));
            var shiftDowntime = data.DowntimesByMachine[machine.Id].Sum(d => d.MinutesWithin(shiftStartUtc, shiftEndUtc, data.NowUtc));

            if (isCurrent)
            {
                hasCurrent = true;
                current = closing is not null ? MachineState.Closed
                    : open is not null ? MachineState.Down
                    : start is not null ? MachineState.Running
                    : MachineState.Idle;
            }

            double? efficiency;
            double w;
            if (closing is not null)
            {
                anyClosed = true;
                net += closing.GoodQuantity;
                unit = closing.Unit;
                efficiency = MachineEfficiency.Calculate(capacity, duration, duration, shiftDowntime, closing.GoodQuantity);
                w = duration;
                product = closing.Product?.Name ?? product;
            }
            else if (start is not null)
            {
                anyStarted = true;
                efficiency = MachineEfficiency.Calculate(capacity, duration, elapsed, shiftDowntime, null);
                w = elapsed;
                product = start.Product?.Name ?? product;
            }
            else
            {
                continue;
            }

            if (efficiency is { } e)
            {
                weighted += e * w;
                weight += w;
            }
        }

        var state = hasCurrent ? current
            : anyClosed ? MachineState.Closed
            : anyStarted ? MachineState.Running
            : MachineState.Idle;

        return new MachineDay(machine.Id, day, state, weight > 0 ? weighted / weight : null,
            dayDowntimes.Sum(d => d.DurationMinutes(data.NowUtc)), dayDowntimes.Count, product,
            state == MachineState.Down ? open?.Reason.Name : null, net, unit);
    }

    /// <summary>Hat verimi = verisi olan makinelerin verim ortalaması (eski sistemle aynı kural).</summary>
    public static double? LineEfficiency(IEnumerable<MachineDay> machines)
    {
        var values = machines.Where(m => m.Efficiency is not null).Select(m => m.Efficiency!.Value).ToList();
        return values.Count == 0 ? null : values.Average();
    }

    public static MachineStatus Status(Machine machine, MachineDay day) =>
        new(machine.Id, machine.Name, machine.Type, day.State, day.Efficiency, day.ProductName, day.CurrentReason,
            day.DowntimeMinutes, day.DowntimeCount);

    public static LineKpi Kpi(IEnumerable<DayStat> days)
    {
        var list = days.ToList();
        return KpiCalculator.Calculate(list.Sum(d => d.Good), list.Sum(d => d.Scrap), list.Sum(d => d.Target),
            list.Sum(d => d.DowntimeMinutes), list.Sum(d => d.PlannedMinutes));
    }

    public static IReadOnlyList<ReasonTotal> Reasons(IEnumerable<DowntimeRecord> downtimes, DateTime nowUtc) =>
        downtimes.GroupBy(d => new { d.Reason.Name, d.Reason.Category })
            .Select(g => new ReasonTotal(g.Key.Name, g.Key.Category, g.Count(), g.Sum(d => d.DurationMinutes(nowUtc))))
            .OrderByDescending(r => r.Minutes)
            .ToList();

    public IReadOnlyList<DowntimeItem> Items(IEnumerable<DowntimeRecord> downtimes, DateTime nowUtc, IReadOnlyDictionary<int, string>? shiftNames = null) =>
        downtimes.OrderByDescending(d => d.StartedAtUtc)
            .Select(d => new DowntimeItem(d.Id, d.Machine.Name, d.Reason.Name, _clock.ToLocal(d.StartedAtUtc),
                d.EndedAtUtc is { } end ? _clock.ToLocal(end) : null, d.DurationMinutes(nowUtc), d.OperatorName, d.Note, d.Resolution,
                shiftNames is not null && shiftNames.TryGetValue(d.ShiftId, out var s) ? s : null))
            .ToList();

    public static DayPoint Point(DateOnly date, IEnumerable<DayStat> days)
    {
        var list = days.ToList();
        var good = list.Sum(d => d.Good);
        var target = list.Sum(d => d.Target);
        return new DayPoint(date, good, target, target > 0 ? good / target : null);
    }
}
