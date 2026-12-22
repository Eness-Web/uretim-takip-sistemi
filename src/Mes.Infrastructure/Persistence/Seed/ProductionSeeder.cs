using Mes.Application.Common;
using Mes.Domain.Production;
using Mes.Infrastructure.Production;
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

    /// <summary>Ana veri: vardiyalar, duruş nedenleri, hatlar/makineler, ürünler, kapasiteler, tanklar.</summary>
    public async Task SeedPlantAsync()
    {
        await SeedMasterDataAsync();
        await EnsureMachineLayoutAsync();
        await SeedCapacitiesAsync();
        await SeedTanksAsync();
    }

    /// <summary>Sadece demo veritabanında: örnek hedefler, plan ve son 45 günün sahte kayıtları (her makine kendi hesabının adıyla).</summary>
    public async Task SeedDemoHistoryAsync(IReadOnlyDictionary<int, (Guid UserId, string Name)> machineAccounts)
    {
        await SeedTargetsAsync();
        await SeedPlanAsync();
        await SeedRecipientsAsync();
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

        // Operatör ekranında seçilecek örnek personel; gerçek liste Yönetim Merkezi → Personel'den girilir.
        if (!await _db.Personnel.AnyAsync())
        {
            _db.Personnel.AddRange(Enumerable.Range(1, 6).Select(i => new Personnel { FullName = $"Operatör {i}" }));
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

            // Değerler uydurma örnektir; Kapasiteler ekranından değiştirilir.
            _db.Products.AddRange(
                Product("URN-101", "Ürün-101 (küçük)", a, 54_000, 24),
                Product("URN-102", "Ürün-102 (büyük)", a, 30_000, 12),
                Product("URN-103", "Ürün-103 (orta)", a, 42_000, 24),
                Product("URN-201", "Ürün-201 (küçük)", b, 45_000, 24),
                Product("URN-202", "Ürün-202 (büyük)", b, 24_000, 12),
                Product("URN-203", "Ürün-203 (orta)", b, 33_000, 24),
                Product("URN-301", "Ürün-301 (küçük)", c, 48_000, 24),
                Product("URN-302", "Ürün-302 (büyük)", c, 21_000, 12),
                Product("URN-303", "Ürün-303 (orta)", c, 39_000, 24));
        }

        await _db.SaveChangesAsync();
    }

    private static Product Product(string code, string name, ProductionLine line, int ratePerHour, int piecesPerCase) =>
        new() { Code = code, Name = name, LineId = line.Id, IdealRatePerHour = ratePerHour, PiecesPerCase = piecesPerCase, CasesPerPallet = 100 };

    /// <summary>
    /// Her hatta 5 makine, birbirini besler: 1 ürün besleme, 2 dolum ve kapaklama (ana makine), 3 paketleme, 4 barkod, 5 paletleme.
    /// Ekrandaki adları anonimdir ("Makine 1" … "Makine 5"); tip sadece sayım birimi ve hat üretimi (dolum) için kullanılır.
    /// </summary>
    private static readonly MachineType[] Layout =
        [MachineType.Depalletizing, MachineType.Filling, MachineType.Packing, MachineType.Barcode, MachineType.Palletizing];

    private static readonly int MachinesPerLine = Layout.Length;

    private static string MachineName(int sortOrder) => $"Makine {sortOrder}";

    private static ProductionLine Line(string code, string name, string color, int order) => new()
    {
        Code = code,
        Name = name,
        Color = color,
        SortOrder = order,
        Machines = Enumerable.Range(1, MachinesPerLine)
            .Select(i => new Machine { Name = MachineName(i), Type = Layout[i - 1], SortOrder = i }).ToList()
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
                line.Machines.Add(new Machine { Name = MachineName(i), Type = Layout[i - 1], SortOrder = i });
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
        // Örnek alıcı, örnek direktör hesabına bağlanır: raporu onun yetkisi kadar görür.
        var director = await _db.Users.FirstOrDefaultAsync(u => u.UserName == "direktor");
        if (director is not null && !await _db.ReportRecipients.AnyAsync())
        {
            _db.ReportRecipients.Add(new ReportRecipient { UserId = director.Id, FullName = director.FullName, Email = "rapor@example.com" });
            await _db.SaveChangesAsync();
        }
    }

    /// <summary>Makinenin vardiya kapasitesi, hattın hızından kendi sayım birimine çevrilir: paketleme ve barkod koli, paletleme palet sayar.</summary>
    internal static (CountUnit Unit, int PerShift) CapacityOf(MachineType type, Product product)
    {
        var pieces = product.IdealRatePerHour * 8;
        var unit = OperatorService.DefaultUnit(type);
        return (unit, unit switch
        {
            CountUnit.Case => pieces / product.PiecesPerCase,
            CountUnit.Pallet => pieces / (product.PiecesPerCase * product.CasesPerPallet),
            _ => pieces
        });
    }

    /// <summary>Her makine × ürün için vardiya kapasitesi yoksa ekler. Var olana dokunmaz (ekrandan değiştirilmiş olabilir).</summary>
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

                var (unit, perShift) = CapacityOf(machine.Type, product);
                _db.MachineCapacities.Add(new MachineCapacity
                {
                    MachineId = machine.Id,
                    ProductId = product.Id,
                    Unit = unit,
                    CapacityPerShift = perShift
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

    /// <summary>Örnek aylık üretim planı (hiç plan yoksa): her hattın hedefi ürünlerine hafta hafta bölünür.</summary>
    private async Task SeedPlanAsync()
    {
        if (await _db.PlanItems.AnyAsync())
        {
            return;
        }

        var monthStart = new DateOnly(_clock.Today.Year, _clock.Today.Month, 1);
        var products = await _db.Products.OrderBy(p => p.Code).ToListAsync();
        var targets = await _db.MonthlyTargets.Where(t => t.Year == monthStart.Year && t.Month == monthStart.Month)
            .ToDictionaryAsync(t => t.LineId, t => t.TargetQuantity);
        foreach (var line in products.GroupBy(p => p.LineId).Where(g => targets.GetValueOrDefault(g.Key) >= g.Count()))
        {
            var week = 1;
            foreach (var product in line)
            {
                var (start, end) = ProductionPlanItem.WeekRange(monthStart.Year, monthStart.Month, week);
                _db.PlanItems.Add(new ProductionPlanItem
                {
                    LineId = product.LineId,
                    WeekNumber = week,
                    ProductName = product.Name,
                    PlannedQuantity = targets[line.Key] / line.Count(),
                    CapacityPerShift = product.IdealRatePerHour * 8,
                    StartDate = start,
                    EndDate = end
                });
                week = week % 4 + 1;
            }
        }

        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Son 45 gün için gerçekçi ama rastgele makine kayıtları: her makine × vardiya için start, duruşlar ve kapanış.
    /// Tohum (gün, vardiya, makine)'den türetilir: aynı vardiya her kurulumda aynı sayıları üretir.
    /// Kaydı olan (makine, gün, vardiya)'ya ve süren vardiyaya dokunulmaz.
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
                if (shiftEnd > nowLocal)
                {
                    // Süren vardiyaya sahte kayıt yazılmaz: canlı vardiya operatör ekranından gerçekten denenebilsin.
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

                        // O vardiyada herhangi bir kayıt varsa dokunulmaz: operatörün gerçek kaydına sahte üretim eklenmesin.
                        if (started.Contains(key) || closed.Contains(key))
                        {
                            continue;
                        }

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
                            CapacityPerShift = cap.CapacityPerShift,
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
            _logger.LogInformation("Demo üretim verisi: {Count} boş vardiya dolduruldu.", added);
        }
    }
}
