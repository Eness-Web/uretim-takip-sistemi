using Mes.Application.Auditing;
using Mes.Application.Authorization;
using Mes.Application.Common;
using Mes.Application.Production;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Production;

/// <summary>
/// Operatör akışı. Kurallar:
/// - Kullanıcı sadece erişim alanındaki makinelerde işlem yapar (makine hesabı = tek makine).
/// - Her işlemde vardiya ve personel seçilmiş olmalı; seçilen vardiya o an çalışan vardiya olmalı. Kayda personelin adı yazılır.
/// - Bir makine bir vardiyada bir kez başlatılır (Start) ve bir kez kapatılır (Kapanış / üretim sonu).
/// - Duruş vardiyada birden çok kez açılabilir; aynı anda tek açık duruş olur. Kapatırken arıza sebebi ve çözüm zorunlu.
/// - Kapanış için makine bu vardiyada başlatılmış olmalı ve açık duruşu olmamalı.
/// - Biten vardiyanın kapanışı 1 saat daha girilebilir ve düzeltilebilir (ShiftSchedule.LateClosing); start ve duruş sadece çalışan vardiyaya yazılır.
/// - Operatör kayıtları sadece DÜZELTİR (içinde bulunduğu vardiyada); bitmiş vardiyayı production.edit-past (hat mühendisi),
///   iptal (silme) sadece production.delete (sistem yöneticisi) yapar.
/// </summary>
internal sealed class OperatorService : IOperatorService
{
    private const string OutOfScopeMessage = "Bu makine erişim alanınızda değil.";

    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly IPlantClock _clock;
    private readonly IAuditLogger _audit;
    private readonly IUserAccessService _access;
    private readonly IProductionNotifier _notifier;

    public OperatorService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, IPlantClock clock, IAuditLogger audit,
        IUserAccessService access, IProductionNotifier notifier)
    {
        _notifier = notifier;
        _dbFactory = dbFactory;
        _guard = guard;
        _clock = clock;
        _audit = audit;
        _access = access;
    }

    public async Task<IReadOnlyList<LineMachines>> GetMachinesAsync()
    {
        await _guard.RequireAsync(PermissionKeys.ProductionRecord);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await LoadTreeAsync(db, await _access.GetCurrentAsync());
    }

    /// <summary>Hat → makine ağacı, erişim alanına göre süzülmüş (görünecek makinesi olmayan hat listelenmez).</summary>
    internal static async Task<IReadOnlyList<LineMachines>> LoadTreeAsync(MesDbContext db, AccessScope scope)
    {
        var lines = await db.Lines.AsNoTracking().Include(l => l.Machines.Where(m => m.IsActive).OrderBy(m => m.SortOrder))
            .Where(l => l.IsActive).OrderBy(l => l.SortOrder).ToListAsync();
        return lines
            .Select(l => new LineMachines(new LineOption(l.Id, l.Name, l.Color),
                l.Machines.Where(m => scope.CanSeeMachine(m.Id, l.Id)).Select(m => new MachineOption(m.Id, m.Name, m.Type)).ToList()))
            .Where(l => l.Machines.Count > 0)
            .ToList();
    }

    public async Task<OperatorPanel?> GetPanelAsync(int machineId)
    {
        var actor = await _guard.RequireAsync(PermissionKeys.ProductionRecord);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var machine = await db.Machines.AsNoTracking().Include(m => m.Line).FirstOrDefaultAsync(m => m.Id == machineId && m.IsActive);
        var current = await GetCurrentShiftAsync(db);
        if (machine is null || current is null || !(await _access.GetCurrentAsync()).CanSeeMachine(machine.Id, machine.LineId))
        {
            return null; // erişim alanı dışındaki makine "yok" gibi davranır
        }

        var (shift, date) = current.Value;
        var now = _clock.UtcNow;

        var capacities = await db.MachineCapacities.AsNoTracking().Where(c => c.MachineId == machineId).ToDictionaryAsync(c => c.ProductId);
        var products = (await db.Products.AsNoTracking().Where(p => p.LineId == machine.LineId && p.IsActive).OrderBy(p => p.Code).ToListAsync())
            .Select(p =>
            {
                var cap = capacities.GetValueOrDefault(p.Id);
                return new ProductOption(p.Id, p.Code, p.Name, p.PiecesPerCase, cap?.CapacityPerShift, cap?.Unit ?? DefaultUnit(machine.Type));
            }).ToList();
        var reasons = await db.DowntimeReasons.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.Category).ThenBy(r => r.Name)
            .Select(r => new ReasonOption(r.Id, r.Name, r.Category)).ToListAsync();

        var start = await db.MachineStarts.AsNoTracking().Include(s => s.Product)
            .FirstOrDefaultAsync(s => s.MachineId == machineId && s.ProductionDate == date && s.ShiftId == shift.Id && !s.IsCancelled);
        var closing = await db.ProductionRecords.AsNoTracking().Include(r => r.Product)
            .FirstOrDefaultAsync(r => r.MachineId == machineId && r.ProductionDate == date && r.ShiftId == shift.Id && !r.IsCancelled);
        var open = await db.DowntimeRecords.AsNoTracking().Include(d => d.Reason)
            .FirstOrDefaultAsync(d => d.MachineId == machineId && d.EndedAtUtc == null && !d.IsCancelled);
        var shiftDowntimes = await db.DowntimeRecords.AsNoTracking()
            .Where(d => d.MachineId == machineId && d.ProductionDate == date && d.ShiftId == shift.Id && !d.IsCancelled).ToListAsync();

        var todayStarts = await db.MachineStarts.CountAsync(s => s.MachineId == machineId && s.ProductionDate == date && !s.IsCancelled);
        var todayClosings = await db.ProductionRecords.CountAsync(r => r.MachineId == machineId && r.ProductionDate == date && !r.IsCancelled);

        var productId = start?.ProductId ?? closing?.ProductId;
        var capacity = productId is null ? null : capacities.GetValueOrDefault(productId.Value);
        var unit = closing?.Unit ?? capacity?.Unit ?? DefaultUnit(machine.Type);
        // Kapanmış vardiya, kapanış anında saklanan kapasiteyle hesaplanır.
        var capacityPerShift = closing is { CapacityPerShift: > 0 } ? closing.CapacityPerShift : capacity?.CapacityPerShift;

        var shiftStart = date.ToDateTime(shift.Start);
        var shiftStartUtc = _clock.ToUtc(shiftStart);
        // Önceki vardiyadan süren duruşun bu vardiyaya düşen kısmı da sayılır.
        var downtimeMinutes = (await db.DowntimeRecords.AsNoTracking()
                .Where(d => d.MachineId == machineId && !d.IsCancelled && (d.EndedAtUtc == null || d.EndedAtUtc > shiftStartUtc)).ToListAsync())
            .Sum(d => d.MinutesWithin(shiftStartUtc, now, now));
        var elapsed = (_clock.ToLocal(now) - shiftStart).TotalMinutes;
        var efficiency = capacityPerShift is null ? null
            : MachineEfficiency.Calculate(capacityPerShift.Value, shift.DurationMinutes,
                closing is null ? elapsed : shift.DurationMinutes, downtimeMinutes, closing?.GoodQuantity);

        var state = closing is not null ? MachineState.Closed
            : open is not null ? MachineState.Down
            : start is not null ? MachineState.Running
            : MachineState.Idle;

        return new OperatorPanel(
            machine.Id, machine.Name, machine.Type, new LineOption(machine.Line.Id, machine.Line.Name, machine.Line.Color),
            new ShiftInfo(shift.Id, shift.Name, shift.Start, shift.End, date), state, unit,
            start is null ? null : new MachineStartItem(start.Id, start.Product.Name, _clock.ToLocal(start.StartedAtUtc), start.OperatorName, start.Note),
            open is null ? null : new OpenDowntimeItem(open.Id, machine.Id, machine.Name, open.Reason.Name, _clock.ToLocal(open.StartedAtUtc),
                open.DurationMinutes(now), open.OperatorName, open.Note),
            // Kapanış bu vardiyanın kaydı: operatör düzeltebilir.
            closing is null ? null : new ClosingItem(closing.Id, closing.Product.Name, closing.GoodQuantity, closing.ScrapQuantity, closing.Unit,
                _clock.ToLocal(closing.CreatedAtUtc), closing.OperatorName, CanEdit: true),
            todayStarts, shiftDowntimes.Count + await db.DowntimeRecords.CountAsync(d => d.MachineId == machineId && d.ProductionDate == date
                && d.ShiftId != shift.Id && !d.IsCancelled), todayClosings,
            downtimeMinutes, capacityPerShift, efficiency, products, reasons,
            await db.Shifts.AsNoTracking().OrderBy(s => s.SortOrder).Select(s => new ShiftOption(s.Id, s.Name, s.Start, s.End)).ToListAsync(),
            await db.Personnel.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.FullName).Select(p => new PersonOption(p.Id, p.FullName)).ToListAsync(),
            await GetLateClosingAsync(db, machine, capacities));
    }

    /// <summary>Son 1 saatte biten vardiyada makine başlatılmış ama kapatılmamışsa o vardiya.</summary>
    private async Task<LateClosingInfo?> GetLateClosingAsync(MesDbContext db, Machine machine, Dictionary<int, MachineCapacity> capacities)
    {
        if (await GetJustEndedShiftAsync(db) is not { } ended) return null;
        var (shift, date) = ended;

        var start = await db.MachineStarts.AsNoTracking().Include(s => s.Product)
            .FirstOrDefaultAsync(s => s.MachineId == machine.Id && s.ProductionDate == date && s.ShiftId == shift.Id && !s.IsCancelled);
        if (start is null || await db.ProductionRecords.AnyAsync(r =>
                r.MachineId == machine.Id && r.ProductionDate == date && r.ShiftId == shift.Id && !r.IsCancelled))
        {
            return null;
        }

        var capacity = capacities.GetValueOrDefault(start.ProductId);
        return new LateClosingInfo(new ShiftInfo(shift.Id, shift.Name, shift.Start, shift.End, date), start.Product.Name,
            capacity?.Unit ?? DefaultUnit(machine.Type), capacity?.CapacityPerShift,
            ShiftSchedule.StartOf(shift, date).AddMinutes(shift.DurationMinutes) + ShiftSchedule.LateClosing);
    }

    public async Task<OperationResult> StartMachineAsync(MachineStartModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionRecord)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (model.Note?.Length > 500) return OperationResult.Fail("Not en fazla 500 karakter olabilir.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var machine = await db.Machines.FirstOrDefaultAsync(m => m.Id == model.MachineId && m.IsActive);
        if (machine is null) return OperationResult.Fail("Makine bulunamadı.");
        if (!await InScopeAsync(machine)) return OperationResult.Fail(OutOfScopeMessage);

        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == model.ProductId && p.IsActive);
        if (product is null || product.LineId != machine.LineId) return OperationResult.Fail("Seçilen ürün bu hatta üretilmiyor.");

        var current = await GetCurrentShiftAsync(db);
        if (current is null) return OperationResult.Fail("Şu an tanımlı bir vardiya yok.");
        var (shift, date) = current.Value;
        var (person, choiceError) = await CheckChoiceAsync(db, shift, model);
        if (person is null) return OperationResult.Fail(choiceError!);

        if (await db.MachineStarts.AnyAsync(s => s.MachineId == machine.Id && s.ProductionDate == date && s.ShiftId == shift.Id && !s.IsCancelled))
        {
            return OperationResult.Fail("Bu makine bu vardiyada zaten başlatılmış. Yanlışsa kaydı düzeltin.");
        }

        var start = new MachineStart
        {
            MachineId = machine.Id,
            ProductId = product.Id,
            ShiftId = shift.Id,
            ProductionDate = date,
            StartedAtUtc = _clock.UtcNow,
            Note = Clean(model.Note),
            PersonnelId = person.Id,
            OperatorId = actor.UserId!.Value,
            OperatorName = person.FullName
        };
        db.MachineStarts.Add(start);
        await db.SaveChangesAsync();

        await CompletedAsync(actor, AuditAction.MachineStarted, "MachineStart", start.Id,
            new { Machine = machine.Name, Operator = person.FullName, Product = product.Code, Shift = shift.Name, Date = date });
        return OperationResult.Ok();
    }

    public async Task<OperationResult> StartDowntimeAsync(DowntimeStartModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionRecord)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (model.Note?.Length > 500) return OperationResult.Fail("Not en fazla 500 karakter olabilir.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var machine = await db.Machines.FirstOrDefaultAsync(m => m.Id == model.MachineId && m.IsActive);
        var reason = await db.DowntimeReasons.FirstOrDefaultAsync(r => r.Id == model.ReasonId && r.IsActive);
        if (machine is null || reason is null) return OperationResult.Fail("Makine veya duruş nedeni geçersiz.");
        if (!await InScopeAsync(machine)) return OperationResult.Fail(OutOfScopeMessage);

        if (await db.DowntimeRecords.AnyAsync(d => d.MachineId == machine.Id && d.EndedAtUtc == null && !d.IsCancelled))
        {
            return OperationResult.Fail($"{machine.Name} için zaten açık bir duruş var. Önce onu bitirin.");
        }

        var current = await GetCurrentShiftAsync(db);
        if (current is null) return OperationResult.Fail("Şu an tanımlı bir vardiya yok.");
        var (shift, date) = current.Value;
        var (person, choiceError) = await CheckChoiceAsync(db, shift, model);
        if (person is null) return OperationResult.Fail(choiceError!);

        if (await db.ProductionRecords.AnyAsync(r => r.MachineId == machine.Id && r.ProductionDate == date && r.ShiftId == shift.Id && !r.IsCancelled))
        {
            return OperationResult.Fail("Bu vardiyanın kapanışı girilmiş; duruş açılamaz.");
        }

        var record = new DowntimeRecord
        {
            MachineId = machine.Id,
            ReasonId = reason.Id,
            ShiftId = shift.Id,
            ProductionDate = date,
            StartedAtUtc = _clock.UtcNow,
            Note = Clean(model.Note),
            PersonnelId = person.Id,
            OperatorId = actor.UserId!.Value,
            OperatorName = person.FullName
        };
        db.DowntimeRecords.Add(record);
        await db.SaveChangesAsync();

        await CompletedAsync(actor, AuditAction.DowntimeStarted, "Downtime", record.Id, new { Machine = machine.Name, Operator = person.FullName, Reason = reason.Name });
        return OperationResult.Ok();
    }

    public async Task<OperationResult> EndDowntimeAsync(DowntimeEndModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionRecord)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (string.IsNullOrWhiteSpace(model.Cause) || string.IsNullOrWhiteSpace(model.Resolution))
        {
            return OperationResult.Fail("Arıza sebebi ve çözümü yazılmadan duruş kapatılamaz.");
        }

        if (model.Cause.Length > 500 || model.Resolution.Length > 500)
        {
            return OperationResult.Fail("Arıza sebebi ve çözüm en fazla 500 karakter olabilir.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var record = await db.DowntimeRecords.Include(d => d.Machine).FirstOrDefaultAsync(d => d.Id == model.DowntimeId && !d.IsCancelled);
        if (record is null) return OperationResult.Fail("Duruş bulunamadı.");
        if (!await InScopeAsync(record.Machine)) return OperationResult.Fail(OutOfScopeMessage);
        if (!record.IsOpen) return OperationResult.Fail("Bu duruş zaten bitirilmiş.");

        var current = await GetCurrentShiftAsync(db);
        if (current is null) return OperationResult.Fail("Şu an tanımlı bir vardiya yok.");
        var (person, choiceError) = await CheckChoiceAsync(db, current.Value.Shift, model);
        if (person is null) return OperationResult.Fail(choiceError!);

        record.End(_clock.UtcNow, model.Cause, model.Resolution, person.FullName);
        await db.SaveChangesAsync();

        await CompletedAsync(actor, AuditAction.DowntimeEnded, "Downtime", record.Id,
            new { Machine = record.Machine.Name, Operator = person.FullName, Minutes = Math.Round(record.DurationMinutes(_clock.UtcNow)), record.Cause, record.Resolution });
        return OperationResult.Ok();
    }

    public async Task<OperationResult> CloseShiftAsync(ClosingModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionRecord)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (model.GoodQuantity < 0 || model.ScrapQuantity < 0) return OperationResult.Fail("Miktarlar negatif olamaz.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var machine = await db.Machines.FirstOrDefaultAsync(m => m.Id == model.MachineId && m.IsActive);
        if (machine is null) return OperationResult.Fail("Makine bulunamadı.");
        if (!await InScopeAsync(machine)) return OperationResult.Fail(OutOfScopeMessage);

        var current = await GetCurrentShiftAsync(db);
        if (current is null) return OperationResult.Fail("Şu an tanımlı bir vardiya yok.");
        // Yeni biten vardiya seçildiyse kayıt ona yazılır (1 saat ek süre).
        var ended = await GetJustEndedShiftAsync(db);
        var isLate = ended is { } e && e.Shift.Id == model.ShiftId;
        var (shift, date) = isLate ? ended!.Value : current.Value;
        var (person, choiceError) = await CheckChoiceAsync(db, shift, model);
        if (person is null) return OperationResult.Fail(choiceError!);

        var start = await db.MachineStarts.Include(s => s.Product)
            .FirstOrDefaultAsync(s => s.MachineId == machine.Id && s.ProductionDate == date && s.ShiftId == shift.Id && !s.IsCancelled);
        if (start is null)
        {
            return OperationResult.Fail(isLate
                ? $"{shift.Name} vardiyasında bu makine başlatılmamış; kapanış girilemez."
                : "Makine bu vardiyada başlatılmamış. Önce Start kaydı girin.");
        }

        // Geç kapanışta süren duruş engel değil: duruş yeni vardiyada devam ediyor olabilir.
        if (!isLate && await db.DowntimeRecords.AnyAsync(d => d.MachineId == machine.Id && d.EndedAtUtc == null && !d.IsCancelled))
        {
            return OperationResult.Fail("Açık duruş var. Kapanıştan önce duruşu bitirin.");
        }

        if (await db.ProductionRecords.AnyAsync(r => r.MachineId == machine.Id && r.ProductionDate == date && r.ShiftId == shift.Id && !r.IsCancelled))
        {
            return OperationResult.Fail("Bu vardiyanın kapanışı zaten girilmiş. Yanlışsa kaydı düzeltin.");
        }

        var capacity = await db.MachineCapacities.FirstOrDefaultAsync(c => c.MachineId == machine.Id && c.ProductId == start.ProductId);
        var record = new ProductionRecord
        {
            LineId = machine.LineId,
            MachineId = machine.Id,
            Unit = capacity?.Unit ?? DefaultUnit(machine.Type),
            ProductId = start.ProductId,
            ShiftId = shift.Id,
            ProductionDate = date,
            CapacityPerShift = capacity?.CapacityPerShift ?? 0,
            GoodQuantity = model.GoodQuantity,
            ScrapQuantity = model.ScrapQuantity,
            PersonnelId = person.Id,
            OperatorId = actor.UserId!.Value,
            OperatorName = person.FullName,
            CreatedAtUtc = _clock.UtcNow
        };
        db.ProductionRecords.Add(record);
        await db.SaveChangesAsync();

        await CompletedAsync(actor, AuditAction.ShiftClosed, "ProductionRecord", record.Id,
            new { Machine = machine.Name, Operator = person.FullName, Product = start.Product.Code, Net = record.GoodQuantity, Scrap = record.ScrapQuantity, Unit = record.Unit, Shift = shift.Name, Date = date, Late = isLate });
        return OperationResult.Ok();
    }

    public async Task<RecordEditModel?> GetEditAsync(HistoryKind kind, long id)
    {
        var actor = await _guard.RequireAsync(PermissionKeys.ProductionRecord);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var target = await LoadTargetAsync(db, kind, id);
        if (target is null || target.IsCancelled || !await CanEditAsync(db, actor, target)) return null;

        return kind switch
        {
            HistoryKind.Start => new RecordEditModel { Kind = kind, Id = id, PersonnelId = target.Start!.PersonnelId ?? 0, ProductId = target.Start.ProductId, Note = target.Start.Note },
            HistoryKind.Downtime => new RecordEditModel
            {
                Kind = kind, Id = id, PersonnelId = target.Downtime!.PersonnelId ?? 0, ReasonId = target.Downtime.ReasonId, Note = target.Downtime.Note,
                DowntimeEnded = !target.Downtime.IsOpen, Cause = target.Downtime.Cause, Resolution = target.Downtime.Resolution
            },
            _ => new RecordEditModel
            {
                Kind = kind, Id = id, PersonnelId = target.Closing!.PersonnelId ?? 0, GoodQuantity = target.Closing.GoodQuantity, ScrapQuantity = target.Closing.ScrapQuantity
            }
        };
    }

    public async Task<OperationResult> EditAsync(RecordEditModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionRecord)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (model.Note?.Length > 500 || model.Cause?.Length > 500 || model.Resolution?.Length > 500)
        {
            return OperationResult.Fail("Metin alanları en fazla 500 karakter olabilir.");
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var target = await LoadTargetAsync(db, model.Kind, model.Id);
        if (target is null) return OperationResult.Fail("Kayıt bulunamadı.");
        if (!await InScopeAsync(target.Machine)) return OperationResult.Fail(OutOfScopeMessage);
        if (target.IsCancelled) return OperationResult.Fail("İptal edilmiş kayıt düzeltilemez.");
        if (!await CanEditAsync(db, actor, target))
        {
            return OperationResult.Fail("Sadece içinde bulunduğunuz vardiyanın kayıtlarını düzeltebilirsiniz.");
        }

        // Yanlış seçilen personel de düzeltilebilir. Pasife alınmış personel, zaten kayıttaki kişiyse kalabilir.
        Personnel? person = null;
        var currentPersonId = target.Start?.PersonnelId ?? target.Downtime?.PersonnelId ?? target.Closing?.PersonnelId ?? 0;
        if (model.PersonnelId != 0 && model.PersonnelId != currentPersonId)
        {
            person = await db.Personnel.FirstOrDefaultAsync(p => p.Id == model.PersonnelId && p.IsActive);
            if (person is null) return OperationResult.Fail("Seçilen operatör listede yok.");
        }

        object before, after;
        switch (model.Kind)
        {
            case HistoryKind.Start:
            {
                var start = target.Start!;
                var product = await db.Products.FirstOrDefaultAsync(p => p.Id == model.ProductId && p.IsActive);
                if (product is null || product.LineId != target.Machine.LineId) return OperationResult.Fail("Seçilen ürün bu hatta üretilmiyor.");

                before = new { start.OperatorName, start.ProductId, start.Note };
                if (person is not null) (start.PersonnelId, start.OperatorName) = (person.Id, person.FullName);
                start.ProductId = product.Id;
                start.Note = Clean(model.Note);

                // Aynı vardiyanın kapanışı varsa ürünü de onunla aynı olsun (kapanışın ürünü start'tan gelir).
                var closing = await db.ProductionRecords.FirstOrDefaultAsync(r => r.MachineId == start.MachineId
                    && r.ProductionDate == start.ProductionDate && r.ShiftId == start.ShiftId && !r.IsCancelled);
                if (closing is not null && closing.ProductId != product.Id)
                {
                    var capacity = await db.MachineCapacities.FirstOrDefaultAsync(c => c.MachineId == start.MachineId && c.ProductId == product.Id);
                    closing.ProductId = product.Id;
                    closing.CapacityPerShift = capacity?.CapacityPerShift ?? 0;
                    closing.Unit = capacity?.Unit ?? DefaultUnit(target.Machine.Type);
                }

                after = new { start.OperatorName, start.ProductId, start.Note };
                break;
            }
            case HistoryKind.Downtime:
            {
                var downtime = target.Downtime!;
                if (!await db.DowntimeReasons.AnyAsync(r => r.Id == model.ReasonId && r.IsActive)) return OperationResult.Fail("Duruş nedeni geçersiz.");
                if (!downtime.IsOpen && (string.IsNullOrWhiteSpace(model.Cause) || string.IsNullOrWhiteSpace(model.Resolution)))
                {
                    return OperationResult.Fail("Bitmiş duruşta arıza sebebi ve çözüm boş bırakılamaz.");
                }

                before = new { downtime.OperatorName, downtime.ReasonId, downtime.Note, downtime.Cause, downtime.Resolution };
                if (person is not null) (downtime.PersonnelId, downtime.OperatorName) = (person.Id, person.FullName);
                downtime.ReasonId = model.ReasonId;
                downtime.Note = Clean(model.Note);
                if (!downtime.IsOpen)
                {
                    downtime.Cause = model.Cause!.Trim();
                    downtime.Resolution = model.Resolution!.Trim();
                }

                after = new { downtime.OperatorName, downtime.ReasonId, downtime.Note, downtime.Cause, downtime.Resolution };
                break;
            }
            default:
            {
                var closing = target.Closing!;
                if (model.GoodQuantity < 0 || model.ScrapQuantity < 0) return OperationResult.Fail("Miktarlar negatif olamaz.");
                if (model.GoodQuantity > 10_000_000 || model.ScrapQuantity > 10_000_000) return OperationResult.Fail("Miktar çok büyük.");

                before = new { closing.OperatorName, Net = closing.GoodQuantity, Scrap = closing.ScrapQuantity };
                if (person is not null) (closing.PersonnelId, closing.OperatorName) = (person.Id, person.FullName);
                closing.GoodQuantity = model.GoodQuantity;
                closing.ScrapQuantity = model.ScrapQuantity;
                after = new { closing.OperatorName, Net = closing.GoodQuantity, Scrap = closing.ScrapQuantity };
                break;
            }
        }

        await db.SaveChangesAsync();
        await CompletedAsync(actor, AuditAction.Edited, EntityType(model.Kind), model.Id, new { Machine = target.Machine.Name, Before = before, After = after });
        return OperationResult.Ok();
    }

    public async Task<OperationResult> CancelAsync(HistoryKind kind, long id)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionDelete)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var target = await LoadTargetAsync(db, kind, id);
        if (target is null) return OperationResult.Fail("Kayıt bulunamadı.");
        if (!await InScopeAsync(target.Machine)) return OperationResult.Fail(OutOfScopeMessage);
        if (target.IsCancelled) return OperationResult.Ok();

        var now = _clock.UtcNow;
        switch (kind)
        {
            case HistoryKind.Start:
            {
                var start = target.Start!;
                var hasClosing = await db.ProductionRecords.AnyAsync(r => r.MachineId == start.MachineId
                    && r.ProductionDate == start.ProductionDate && r.ShiftId == start.ShiftId && !r.IsCancelled);
                if (hasClosing) return OperationResult.Fail("Bu vardiyanın kapanışı var. Önce kapanışı silin.");
                start.IsCancelled = true;
                start.CancelledAtUtc = now;
                break;
            }
            case HistoryKind.Downtime:
                target.Downtime!.IsCancelled = true;
                target.Downtime.CancelledAtUtc = now;
                break;
            default:
                target.Closing!.IsCancelled = true;
                target.Closing.CancelledAtUtc = now;
                break;
        }

        await db.SaveChangesAsync();
        await CompletedAsync(actor, AuditAction.Cancelled, EntityType(kind), id, new { Machine = target.Machine.Name, target.OperatorName, target.ProductionDate });
        return OperationResult.Ok();
    }

    public async Task<IReadOnlyList<HistoryEntry>> GetHistoryAsync(int machineId, int days = 7)
    {
        var actor = await _guard.RequireAsync(PermissionKeys.ProductionRecord);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var machine = await db.Machines.AsNoTracking().FirstOrDefaultAsync(m => m.Id == machineId);
        if (machine is null || !await InScopeAsync(machine)) return [];

        var canDelete = await _guard.HasAsync(actor, PermissionKeys.ProductionDelete);
        var canEditPast = canDelete || await _guard.HasAsync(actor, PermissionKeys.ProductionEditPast);
        var current = await GetCurrentShiftAsync(db);
        var ended = await GetJustEndedShiftAsync(db);
        bool Editable(DateOnly date, int shiftId, bool cancelled, bool isClosing = false) =>
            !cancelled && (canEditPast || IsShift(current, date, shiftId) || isClosing && IsShift(ended, date, shiftId));

        var from = _clock.Today.AddDays(-Math.Clamp(days, 1, 31));
        var now = _clock.UtcNow;
        var shifts = await db.Shifts.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);

        var starts = await db.MachineStarts.AsNoTracking().Include(s => s.Product)
            .Where(s => s.MachineId == machineId && s.ProductionDate >= from).ToListAsync();
        var downtimes = await db.DowntimeRecords.AsNoTracking().Include(d => d.Reason)
            .Where(d => d.MachineId == machineId && d.ProductionDate >= from).ToListAsync();
        var closings = await db.ProductionRecords.AsNoTracking().Include(r => r.Product)
            .Where(r => r.MachineId == machineId && r.ProductionDate >= from).ToListAsync();

        var entries = new List<HistoryEntry>();
        entries.AddRange(starts.Select(s => new HistoryEntry(s.Id, HistoryKind.Start, _clock.ToLocal(s.StartedAtUtc), shifts[s.ShiftId],
            s.Product.Name, s.Note, s.OperatorName, s.IsCancelled,
            Editable(s.ProductionDate, s.ShiftId, s.IsCancelled), canDelete && !s.IsCancelled)));
        entries.AddRange(downtimes.Select(d => new HistoryEntry(d.Id, HistoryKind.Downtime, _clock.ToLocal(d.StartedAtUtc), shifts[d.ShiftId],
            d.Reason.Name, DowntimeDetail(d, now), d.OperatorName, d.IsCancelled,
            Editable(d.ProductionDate, d.ShiftId, d.IsCancelled), canDelete && !d.IsCancelled)));
        entries.AddRange(closings.Select(r => new HistoryEntry(r.Id, HistoryKind.Closing, _clock.ToLocal(r.CreatedAtUtc), shifts[r.ShiftId],
            r.Product.Name, $"Net {r.GoodQuantity:N0} · Fire {r.ScrapQuantity:N0} ({UnitName(r.Unit)})", r.OperatorName, r.IsCancelled,
            Editable(r.ProductionDate, r.ShiftId, r.IsCancelled, isClosing: true), canDelete && !r.IsCancelled)));

        return entries.OrderByDescending(e => e.AtLocal).ToList();
    }

    private static string DowntimeDetail(DowntimeRecord d, DateTime now)
    {
        var minutes = Math.Round(d.DurationMinutes(now));
        if (d.IsOpen) return $"Devam ediyor ({minutes} dk)";
        var text = $"{minutes} dk";
        if (d.Cause is not null) text += $" · Sebep: {d.Cause}";
        if (d.Resolution is not null) text += $" · Çözüm: {d.Resolution}";
        if (d.EndedByName is not null && d.EndedByName != d.OperatorName) text += $" · Bitiren: {d.EndedByName}";
        return text;
    }

    internal static CountUnit DefaultUnit(MachineType type) => type switch
    {
        MachineType.Packing or MachineType.Barcode => CountUnit.Case,
        MachineType.Palletizing => CountUnit.Pallet,
        _ => CountUnit.Piece
    };

    private static string UnitName(CountUnit unit) => unit switch
    {
        CountUnit.Case => "koli",
        CountUnit.Pallet => "palet",
        _ => "adet"
    };

    private static string EntityType(HistoryKind kind) => kind switch
    {
        HistoryKind.Start => "MachineStart",
        HistoryKind.Downtime => "Downtime",
        _ => "ProductionRecord"
    };

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Üç kayıt türünü tek tipte toplar (düzeltme/iptal kuralları ortak).</summary>
    private sealed record Target(Machine Machine, DateOnly ProductionDate, int ShiftId, bool IsCancelled, string OperatorName,
        MachineStart? Start = null, DowntimeRecord? Downtime = null, ProductionRecord? Closing = null);

    private static async Task<Target?> LoadTargetAsync(MesDbContext db, HistoryKind kind, long id)
    {
        switch (kind)
        {
            case HistoryKind.Start:
                var s = await db.MachineStarts.Include(x => x.Machine).FirstOrDefaultAsync(x => x.Id == id);
                return s is null ? null : new Target(s.Machine, s.ProductionDate, s.ShiftId, s.IsCancelled, s.OperatorName, Start: s);
            case HistoryKind.Downtime:
                var d = await db.DowntimeRecords.Include(x => x.Machine).FirstOrDefaultAsync(x => x.Id == id);
                return d is null ? null : new Target(d.Machine, d.ProductionDate, d.ShiftId, d.IsCancelled, d.OperatorName, Downtime: d);
            case HistoryKind.Closing:
                var r = await db.ProductionRecords.Include(x => x.Machine).FirstOrDefaultAsync(x => x.Id == id);
                return r is null ? null : new Target(r.Machine, r.ProductionDate, r.ShiftId, r.IsCancelled, r.OperatorName, Closing: r);
            default:
                return null;
        }
    }

    /// <summary>Düzeltme hakkı: kayıt içinde bulunulan vardiyaya ait ya da kullanıcı geçmişi düzeltebilir (hat mühendisi / yönetici).</summary>
    private async Task<bool> CanEditAsync(MesDbContext db, CurrentUserInfo actor, Target target)
    {
        if (!await InScopeAsync(target.Machine)) return false;
        if (await _guard.HasAsync(actor, PermissionKeys.ProductionEditPast) || await _guard.HasAsync(actor, PermissionKeys.ProductionDelete)) return true;
        if (IsShift(await GetCurrentShiftAsync(db), target.ProductionDate, target.ShiftId)) return true;
        return target.Closing is not null && IsShift(await GetJustEndedShiftAsync(db), target.ProductionDate, target.ShiftId);
    }

    private static bool IsShift((Shift Shift, DateOnly ProductionDate)? shift, DateOnly date, int shiftId) =>
        shift is { } s && s.ProductionDate == date && s.Shift.Id == shiftId;

    private async Task<bool> InScopeAsync(Machine machine) =>
        (await _access.GetCurrentAsync()).CanSeeMachine(machine.Id, machine.LineId);

    /// <summary>Vardiya ve personel seçimini sunucuda doğrular; ekran atlansa da seçimsiz kayıt yazılamaz.</summary>
    private static async Task<(Personnel? Person, string? Error)> CheckChoiceAsync(MesDbContext db, Shift current, OperatorActionModel model)
    {
        if (model.ShiftId == 0) return (null, "Vardiya seçin.");
        if (model.PersonnelId == 0) return (null, "Operatör seçin.");
        if (model.ShiftId != current.Id)
        {
            return (null, $"Şu an {current.Name} vardiyası çalışıyor ({current.Start:HH\\:mm}–{current.End:HH\\:mm}). Bu vardiyayı seçin.");
        }

        var person = await db.Personnel.AsNoTracking().FirstOrDefaultAsync(p => p.Id == model.PersonnelId && p.IsActive);
        return person is null ? (null, "Seçilen operatör listede yok.") : (person, null);
    }

    private async Task<(Shift Shift, DateOnly ProductionDate)?> GetCurrentShiftAsync(MesDbContext db)
    {
        var shifts = await db.Shifts.AsNoTracking().ToListAsync();
        return ShiftSchedule.Current(shifts, _clock.LocalNow);
    }

    private async Task<(Shift Shift, DateOnly ProductionDate)?> GetJustEndedShiftAsync(MesDbContext db)
    {
        var shifts = await db.Shifts.AsNoTracking().ToListAsync();
        return ShiftSchedule.JustEnded(shifts, _clock.LocalNow);
    }

    /// <summary>Başarılı her işlemden sonra: denetim kaydını yazar ve açık panolara haber verir.</summary>
    private async Task CompletedAsync(CurrentUserInfo actor, AuditAction action, string type, long id, object details)
    {
        await _audit.LogAsync(new AuditEntry(action, type, id.ToString(), actor.UserId, actor.UserName, details));
        _notifier.Notify();
    }
}
