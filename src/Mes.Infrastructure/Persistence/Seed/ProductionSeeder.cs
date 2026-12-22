using Mes.Application.Common;
using Mes.Domain.Production;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Mes.Infrastructure.Persistence.Seed;

/// <summary>
/// Demo için tamamen SAHTE üretim verisi: hat/makine/ürün isimleri uydurmadır,
/// gerçek bir şirket, hat veya ürünle ilgisi yoktur.
/// Ana veri boşsa ekler. Demo modunda, son 45 günde bitmiş ama hiç kaydı olmayan vardiyaları doldurur:
/// böylece demo günlerce açık kalsa da pano hep güncel görünür. Elle girilmiş kaydı olan vardiyaya dokunmaz (idempotent).
/// </summary>
internal sealed class ProductionSeeder
{
    private const int HistoryDays = 45;

    /// <summary>Sahte arıza sebepleri ve çözümleri (genel ifadeler).</summary>
    private static readonly (string Cause, string Resolution)[] Causes =
    [
        ("Sensör kirlenmiş, okuma yapmıyor.", "Sensör temizlendi, ayarı kontrol edildi."),
        ("Konveyör kayışı gevşemiş.", "Kayış gerildi, makine yeniden başlatıldı."),
        ("Malzeme besleme gecikti.", "Besleme yapıldı, akış normale döndü."),
        ("Ürün geçişinde ayar gerekti.", "Format ayarı yapıldı, deneme ürünü onaylandı."),
        ("Motor aşırı ısındı.", "Soğuma beklendi, fan kontrol edildi.")
    ];

    private readonly MesDbContext _db;
    private readonly IPlantClock _clock;
    private readonly ILogger<ProductionSeeder> _logger;

    public ProductionSeeder(MesDbContext db, IPlantClock clock, ILogger<ProductionSeeder> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Ana veri: vardiyalar, duruş nedenleri, hatlar/makineler, ürünler, kapasiteler, hedefler, tanklar.</summary>
    public async Task SeedPlantAsync()
    {
        await SeedMasterDataAsync();
        await EnsureMachineLayoutAsync();
        await SeedCapacitiesAsync();
        await SeedTargetsAsync();
        await SeedRecipientsAsync();
        await SeedTanksAsync();
    }

    /// <summary>Sadece demo veritabanında: örnek plan ve son 45 günün sahte kayıtları (her makine kendi hesabının adıyla).</summary>
    public async Task SeedDemoHistoryAsync(IReadOnlyDictionary<int, (Guid UserId, string Name)> machineAccounts)
    {
        await SeedPlanAsync();
        await SeedHistoryAsync(machineAccounts);
    }

    private async Task SeedMasterDataAsync()
    {
        if (!await _db.Shifts.AnyAsync())
        {
            _db.Shifts.AddRange(
                new Shift { Name = "Sabah", Start = new TimeOnly(8, 0), End = new TimeOnly(16, 0), SortOrder = 1 },
                new Shift { Name = "Akşam", Start = new TimeOnly(16, 0), End = new TimeOnly(0, 0), SortOrder = 2 },
                new Shift { Name = "Gece", Start = new TimeOnly(0, 0), End = new TimeOnly(8, 0), SortOrder = 3 });
        }

        if (!await _db.DowntimeReasons.AnyAsync())
        {
            _db.DowntimeReasons.AddRange(
                new DowntimeReason { Name = "Mekanik arıza", Category = DowntimeCategory.Unplanned },
                new DowntimeReason { Name = "Elektrik arızası", Category = DowntimeCategory.Unplanned },
                new DowntimeReason { Name = "Malzeme bekleme", Category = DowntimeCategory.Unplanned },
                new DowntimeReason { Name = "Ürün değişimi", Category = DowntimeCategory.Planned },
                new DowntimeReason { Name = "Planlı bakım", Category = DowntimeCategory.Planned },
                new DowntimeReason { Name = "Temizlik", Category = DowntimeCategory.Planned });
        }

        if (!await _db.Lines.AnyAsync())
        {
            var a = Line("A", "A Hattı", "#84cc16", 1);
            var b = Line("B", "B Hattı", "#38bdf8", 2);
            var c = Line("C", "C Hattı", "#c084fc", 3);
            _db.Lines.AddRange(a, b, c);
            await _db.SaveChangesAsync();

            _db.Products.AddRange(
                new Product { Code = "URN-101", Name = "Ürün-101 (küçük)", LineId = a.Id, IdealRatePerHour = 3000 },
                new Product { Code = "URN-102", Name = "Ürün-102 (büyük)", LineId = a.Id, IdealRatePerHour = 2400 },
                new Product { Code = "URN-201", Name = "Ürün-201 (küçük)", LineId = b.Id, IdealRatePerHour = 2000 },
                new Product { Code = "URN-202", Name = "Ürün-202 (büyük)", LineId = b.Id, IdealRatePerHour = 1600 },
                new Product { Code = "URN-301", Name = "Ürün-301 (küçük)", LineId = c.Id, IdealRatePerHour = 3600 },
                new Product { Code = "URN-302", Name = "Ürün-302 (büyük)", LineId = c.Id, IdealRatePerHour = 2800 });
        }

        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Her hatta 5 makine; adları anonim: "Makine 1" … "Makine 5". Tip sadece sayım birimi ve hat üretimi
    /// (dolum makinesi) için kullanılır, ekranda adın yerine geçmez.
    /// </summary>
    private const int MachinesPerLine = 5;

    private static readonly Dictionary<string, MachineType[]> Layouts = new()
    {
        ["A"] = [MachineType.Filling, MachineType.Labeling, MachineType.Packing, MachineType.Palletizing, MachineType.Depalletizing],
        ["B"] = [MachineType.Depalletizing, MachineType.Filling, MachineType.Labeling, MachineType.Packing, MachineType.Palletizing],
        ["C"] = [MachineType.BlowMolding, MachineType.Filling, MachineType.Packing, MachineType.Palletizing, MachineType.Labeling]
    };

    private static MachineType TypeAt(string lineCode, int sortOrder) =>
        Layouts.TryGetValue(lineCode, out var types) && sortOrder <= types.Length ? types[sortOrder - 1] : MachineType.Filling;

    private static string MachineName(int sortOrder) => $"Makine {sortOrder}";

    private static ProductionLine Line(string code, string name, string color, int order) => new()
    {
        Code = code,
        Name = name,
        Color = color,
        SortOrder = order,
        Machines = Enumerable.Range(1, MachinesPerLine)
            .Select(i => new Machine { Name = MachineName(i), Type = TypeAt(code, i), SortOrder = i }).ToList()
    };

    /// <summary>
    /// Eski kurulumlar için: makine adlarını "Makine N" yapar, 5'ten az makinesi olan hatta eksiği ekler.
    /// Makineler silinmez/yeniden yaratılmaz; Id'ler (ve geçmiş kayıtlar) korunur.
    /// </summary>
    private async Task EnsureMachineLayoutAsync()
    {
        var lines = await _db.Lines.Include(l => l.Machines).ToListAsync();
        foreach (var line in lines)
        {
            foreach (var machine in line.Machines)
            {
                machine.Name = MachineName(machine.SortOrder);
            }

            for (var i = line.Machines.Count + 1; i <= MachinesPerLine; i++)
            {
                line.Machines.Add(new Machine { Name = MachineName(i), Type = TypeAt(line.Code, i), SortOrder = i });
            }
        }

        await _db.SaveChangesAsync();
    }

    /// <summary>Geçen ay, bu ay ve gelecek ay için hedef yoksa ekler (ideal kapasitenin %80'i).</summary>
    private async Task SeedTargetsAsync()
    {
        var lines = await _db.Lines.ToListAsync();
        var products = await _db.Products.ToListAsync();
        var today = _clock.Today;

        foreach (var monthStart in new[] { today.AddMonths(-1), today, today.AddMonths(1) }.Select(d => new DateOnly(d.Year, d.Month, 1)))
        {
            foreach (var line in lines)
            {
                if (await _db.MonthlyTargets.AnyAsync(t => t.LineId == line.Id && t.Year == monthStart.Year && t.Month == monthStart.Month))
                {
                    continue;
                }

                var avgRate = products.Where(p => p.LineId == line.Id).Select(p => p.IdealRatePerHour).DefaultIfEmpty(0).Average();
                var days = DateTime.DaysInMonth(monthStart.Year, monthStart.Month);
                _db.MonthlyTargets.Add(new MonthlyTarget
                {
                    LineId = line.Id,
                    Year = monthStart.Year,
                    Month = monthStart.Month,
                    TargetQuantity = (int)(Math.Round(avgRate * 24 * days * 0.8 / 1000) * 1000)
                });
            }
        }

        await _db.SaveChangesAsync();
    }

    private async Task SeedRecipientsAsync()
    {
        if (!await _db.ReportRecipients.AnyAsync())
        {
            _db.ReportRecipients.Add(new ReportRecipient
            {
                FullName = "Örnek Fabrika Müdürü",
                Email = "rapor@example.com",
                Title = "Fabrika Müdürü"
            });
            await _db.SaveChangesAsync();
        }
    }

    /// <summary>Sayım birimi makine tipinden gelir: paketleme koli, paletleme palet, diğerleri adet sayar.</summary>
    internal static (CountUnit Unit, int PiecesPerUnit) UnitOf(MachineType type) => type switch
    {
        MachineType.Packing => (CountUnit.Case, PiecesPerCase),
        MachineType.Palletizing => (CountUnit.Pallet, PiecesPerCase * CasesPerPallet),
        _ => (CountUnit.Piece, 1)
    };

    private const int PiecesPerCase = 24;
    private const int CasesPerPallet = 100;

    /// <summary>Her makine × ürün için vardiya kapasitesi yoksa ekler. Darboğaz dolumdur; diğer makineler %10 hızlıdır.</summary>
    private async Task SeedCapacitiesAsync()
    {
        var machines = await _db.Machines.ToListAsync();
        var products = await _db.Products.ToListAsync();
        var existing = (await _db.MachineCapacities.Select(c => new { c.MachineId, c.ProductId }).ToListAsync())
            .Select(c => (c.MachineId, c.ProductId)).ToHashSet();

        foreach (var machine in machines)
        {
            foreach (var product in products.Where(p => p.LineId == machine.LineId))
            {
                if (existing.Contains((machine.Id, product.Id)))
                {
                    continue;
                }

                var (unit, perUnit) = UnitOf(machine.Type);
                var pieces = product.IdealRatePerHour * 8 * (machine.Type == MachineType.Filling ? 1.0 : 1.1);
                _db.MachineCapacities.Add(new MachineCapacity
                {
                    MachineId = machine.Id,
                    ProductId = product.Id,
                    Unit = unit,
                    CapacityPerShift = (int)Math.Round(pieces / perUnit)
                });
            }
        }

        await _db.SaveChangesAsync();
    }

    /// <summary>Demo gaz tankları. Tedarikçi adı yok; sadece gaz türü ve sıra numarası.</summary>
    private async Task SeedTanksAsync()
    {
        if (await _db.Tanks.AnyAsync())
        {
            return;
        }

        var now = _clock.UtcNow;
        _db.Tanks.AddRange(
            new Tank { Name = "Azot Tankı", Gas = GasType.Nitrogen, CapacityKg = 100_000, CurrentKg = 38_000, PressureBar = 14.8m, SortOrder = 1, UpdatedAtUtc = now, UpdatedByName = "Sistem" },
            new Tank { Name = "CO₂ Tankı 1", Gas = GasType.CarbonDioxide, CapacityKg = 100_000, CurrentKg = 61_000, PressureBar = 14.0m, SortOrder = 2, UpdatedAtUtc = now, UpdatedByName = "Sistem" },
            new Tank { Name = "CO₂ Tankı 2", Gas = GasType.CarbonDioxide, CapacityKg = 100_000, CurrentKg = 22_000, PressureBar = 15.2m, SortOrder = 3, UpdatedAtUtc = now, UpdatedByName = "Sistem" });
        await _db.SaveChangesAsync();
    }

    /// <summary>Örnek aylık üretim planı (hiç plan yoksa): her hattın ürünleri hafta hafta.</summary>
    private async Task SeedPlanAsync()
    {
        if (await _db.PlanItems.AnyAsync())
        {
            return;
        }

        var monthStart = new DateOnly(_clock.Today.Year, _clock.Today.Month, 1);
        var products = await _db.Products.OrderBy(p => p.Code).ToListAsync();
        foreach (var line in products.GroupBy(p => p.LineId))
        {
            var week = 1;
            foreach (var product in line)
            {
                var start = monthStart.AddDays((week - 1) * 7);
                _db.PlanItems.Add(new ProductionPlanItem
                {
                    LineId = product.LineId,
                    WeekNumber = week,
                    ProductName = product.Name,
                    CapacityPerShift = product.IdealRatePerHour * 8,
                    StartDate = start,
                    EndDate = start.AddDays(6)
                });
                week = week % 4 + 1;
            }
        }

        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Son 45 gün için gerçekçi ama rastgele makine kayıtları: her makine × vardiya için start, duruşlar ve kapanış.
    /// Tohum (gün, vardiya, makine)'den türetilir: aynı vardiya her kurulumda aynı sayıları üretir.
    /// Kapanışı olan (makine, gün, vardiya)'ya dokunulmaz; şu anki vardiyaya sadece start eklenir.
    /// </summary>
    private async Task SeedHistoryAsync(IReadOnlyDictionary<int, (Guid UserId, string Name)> machineAccounts)
    {
        var shifts = await _db.Shifts.OrderBy(s => s.SortOrder).ToListAsync();
        var lines = await _db.Lines.Include(l => l.Machines).ToListAsync();
        var products = await _db.Products.ToListAsync();
        var reasons = await _db.DowntimeReasons.ToListAsync();
        var capacities = (await _db.MachineCapacities.ToListAsync()).ToDictionary(c => (c.MachineId, c.ProductId));
        var nowLocal = _clock.LocalNow;
        var from = _clock.Today.AddDays(-HistoryDays);

        var closed = (await _db.ProductionRecords.Where(r => r.ProductionDate >= from)
                .Select(r => new { r.MachineId, r.ProductionDate, r.ShiftId }).Distinct().ToListAsync())
            .Select(k => (k.MachineId, k.ProductionDate, k.ShiftId)).ToHashSet();
        var started = (await _db.MachineStarts.Where(r => r.ProductionDate >= from)
                .Select(r => new { r.MachineId, r.ProductionDate, r.ShiftId }).Distinct().ToListAsync())
            .Select(k => (k.MachineId, k.ProductionDate, k.ShiftId)).ToHashSet();
        var added = 0;

        for (var day = from; day <= _clock.Today; day = day.AddDays(1))
        {
            foreach (var shift in shifts)
            {
                var shiftStart = day.ToDateTime(shift.Start);
                var shiftEnd = shiftStart.AddMinutes(shift.DurationMinutes);
                var finished = shiftEnd <= nowLocal;
                if (!finished)
                {
                    // Süren vardiyaya sahte kayıt yazılmaz: canlı vardiya operatör ekranından gerçekten denenebilsin
                    // (önceden yazılan sahte "start" yüzünden makine başlatılamıyordu).
                    continue;
                }

                foreach (var line in lines)
                {
                    var lineProducts = products.Where(p => p.LineId == line.Id).OrderBy(p => p.Code).ToList();
                    var product = lineProducts[(day.DayNumber / 3) % lineProducts.Count]; // birkaç günde bir ürün değişir

                    foreach (var machine in line.Machines)
                    {
                        if (!machineAccounts.TryGetValue(machine.Id, out var account))
                        {
                            continue; // makine hesabı yoksa (şifre ayarlanmamış) geçmiş yazılmaz
                        }

                        var (operatorId, operatorName) = account;
                        var key = (machine.Id, day, shift.Id);
                        var random = new Random(day.DayNumber * 1000 + shift.Id * 100 + machine.Id);

                        // Şu anki vardiyada makinelerin çoğu çalışıyor görünsün; birkaçı başlatılmamış (Pasif) kalsın.
                        if (!finished && random.Next(5) == 0)
                        {
                            continue;
                        }

                        if (!started.Contains(key))
                        {
                            added++;
                            _db.MachineStarts.Add(new MachineStart
                            {
                                MachineId = machine.Id,
                                ProductId = product.Id,
                                ShiftId = shift.Id,
                                ProductionDate = day,
                                StartedAtUtc = _clock.ToUtc(shiftStart.AddMinutes(random.Next(2, 12))),
                                OperatorId = operatorId,
                                OperatorName = operatorName
                            });
                        }

                        if (!finished || closed.Contains(key))
                        {
                            continue;
                        }

                        added++;
                        var downtimeMinutes = 0.0;
                        if (random.Next(100) < 35)
                        {
                            var reason = reasons[random.Next(reasons.Count)];
                            var duration = random.Next(5, 50);
                            var start = shiftStart.AddMinutes(random.Next(20, shift.DurationMinutes - duration - 10));
                            downtimeMinutes = duration;
                            _db.DowntimeRecords.Add(new DowntimeRecord
                            {
                                MachineId = machine.Id,
                                ReasonId = reason.Id,
                                ShiftId = shift.Id,
                                ProductionDate = day,
                                StartedAtUtc = _clock.ToUtc(start),
                                EndedAtUtc = _clock.ToUtc(start.AddMinutes(duration)),
                                // Kural: kapanmış duruşta sebep ve çözüm hep dolu.
                                Cause = Causes[(day.DayNumber + machine.Id + shift.Id) % Causes.Length].Cause,
                                Resolution = Causes[(day.DayNumber + machine.Id + shift.Id) % Causes.Length].Resolution,
                                OperatorId = operatorId,
                                OperatorName = operatorName
                            });
                        }

                        if (!capacities.TryGetValue((machine.Id, product.Id), out var cap))
                        {
                            continue;
                        }

                        var runRatio = (shift.DurationMinutes - downtimeMinutes) / shift.DurationMinutes;
                        var good = (int)(cap.CapacityPerShift * runRatio * (0.84 + random.NextDouble() * 0.14));
                        var scrap = (int)Math.Round(good * (0.005 + random.NextDouble() * 0.02));

                        _db.ProductionRecords.Add(new ProductionRecord
                        {
                            LineId = line.Id,
                            MachineId = machine.Id,
                            Unit = cap.Unit,
                            ProductId = product.Id,
                            ShiftId = shift.Id,
                            ProductionDate = day,
                            GoodQuantity = good,
                            ScrapQuantity = scrap,
                            OperatorId = operatorId,
                            OperatorName = operatorName,
                            CreatedAtUtc = _clock.ToUtc(shiftEnd.AddMinutes(-5))
                        });
                    }
                }
            }
        }

        if (added > 0)
        {
            await _db.SaveChangesAsync();
            _logger.LogInformation("Demo üretim verisi: {Count} eksik start/kapanış dolduruldu.", added);
        }
    }
}
