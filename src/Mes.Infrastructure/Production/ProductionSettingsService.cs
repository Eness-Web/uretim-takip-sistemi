using Mes.Application.Auditing;
using Mes.Application.Common;
using Mes.Application.Production;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mes.Infrastructure.Production;

internal sealed class ProductionSettingsService : IProductionSettingsService
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly PermissionGuard _guard;
    private readonly IAuditLogger _audit;
    private readonly IPlantClock _clock;

    public ProductionSettingsService(IDbContextFactory<MesDbContext> dbFactory, PermissionGuard guard, IAuditLogger audit, IPlantClock clock)
    {
        _dbFactory = dbFactory;
        _guard = guard;
        _audit = audit;
        _clock = clock;
    }

    public async Task<IReadOnlyList<LineOption>> GetLinesAsync()
    {
        await _guard.RequireAsync(PermissionKeys.ProductionView);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.Lines.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.SortOrder)
            .Select(l => new LineOption(l.Id, l.Name, l.Color)).ToListAsync();
    }

    public async Task<IReadOnlyList<PlanItem>> GetPlanAsync()
    {
        await _guard.RequireAsync(PermissionKeys.ProductionManage);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.PlanItems.AsNoTracking()
            .OrderBy(p => p.Line.SortOrder).ThenBy(p => p.WeekNumber).ThenBy(p => p.Id)
            .Select(p => new PlanItem(p.Id, p.LineId, p.Line.Name, p.Line.Color, p.WeekNumber, p.ProductName, p.CapacityPerShift, p.StartDate, p.EndDate))
            .ToListAsync();
    }

    public async Task<OperationResult> SavePlanItemAsync(PlanEditModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        var name = model.ProductName?.Trim() ?? "";
        if (name.Length == 0) return OperationResult.Fail("Ürün adı zorunlu");
        if (name.Length > 100) return OperationResult.Fail("Ürün adı en fazla 100 karakter olabilir.");
        if (model.WeekNumber is < 1 or > 4) return OperationResult.Fail("Hafta 1 ile 4 arasında olmalı.");
        if (model.CapacityPerShift is < 0 or > 100_000_000) return OperationResult.Fail("Kapasite 0 ile 100.000.000 arasında olmalı.");
        if (model.StartDate is { } s && model.EndDate is { } e && e < s) return OperationResult.Fail("Bitiş tarihi başlangıçtan önce olamaz.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await db.Lines.AnyAsync(l => l.Id == model.LineId)) return OperationResult.Fail("Hat bulunamadı.");

        ProductionPlanItem item;
        if (model.Id is { } id)
        {
            item = await db.PlanItems.FirstOrDefaultAsync(p => p.Id == id) ?? throw new InvalidOperationException("Plan satırı bulunamadı.");
        }
        else
        {
            item = new ProductionPlanItem();
            db.PlanItems.Add(item);
        }

        var before = model.Id is null ? null : new { item.ProductName, item.CapacityPerShift, item.StartDate, item.EndDate };
        item.LineId = model.LineId;
        item.WeekNumber = model.WeekNumber;
        item.ProductName = name;
        item.CapacityPerShift = model.CapacityPerShift;
        item.StartDate = model.StartDate;
        item.EndDate = model.EndDate;
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(model.Id is null ? AuditAction.Created : AuditAction.Updated, "PlanItem", item.Id.ToString(),
            actor.UserId, actor.UserName,
            new { Before = before, After = new { item.LineId, item.WeekNumber, item.ProductName, item.CapacityPerShift, item.StartDate, item.EndDate } }));
        return OperationResult.Ok();
    }

    public async Task<OperationResult> DeletePlanItemAsync(int id)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var item = await db.PlanItems.FirstOrDefaultAsync(p => p.Id == id);
        if (item is null) return OperationResult.Fail("Plan satırı bulunamadı.");

        // Plan bir niyet kaydıdır (üretim kaydı değil); silinebilir, iz audit log'da kalır.
        db.PlanItems.Remove(item);
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(AuditAction.Deleted, "PlanItem", id.ToString(), actor.UserId, actor.UserName,
            new { item.LineId, item.WeekNumber, item.ProductName }));
        return OperationResult.Ok();
    }

    public async Task<OperationResult> DeleteRecipientAsync(int id)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var recipient = await db.ReportRecipients.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == id);
        if (recipient is null) return OperationResult.Fail("Alıcı bulunamadı.");

        // Alıcı bir sistem kullanıcısı değil, sadece e-posta listesi satırı; silinebilir, iz audit log'da kalır.
        db.ReportRecipients.Remove(recipient);
        await db.SaveChangesAsync();
        await _audit.LogAsync(new AuditEntry(AuditAction.Deleted, "ReportRecipient", id.ToString(), actor.UserId, actor.UserName,
            new { recipient.FullName, recipient.Email }));
        return OperationResult.Ok();
    }

    public async Task<IReadOnlyList<LineTarget>> GetTargetsAsync(int year, int month)
    {
        await _guard.RequireAsync(PermissionKeys.ProductionManage);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var targets = await db.MonthlyTargets.AsNoTracking().Where(t => t.Year == year && t.Month == month)
            .ToDictionaryAsync(t => t.LineId, t => t.TargetQuantity);
        var lines = await db.Lines.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.SortOrder).ToListAsync();

        return lines.Select(l => new LineTarget(l.Id, l.Name, l.Color, targets.TryGetValue(l.Id, out var t) ? t : null)).ToList();
    }

    public async Task<OperationResult> SaveTargetsAsync(int year, int month, IReadOnlyDictionary<int, int?> targets)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (month is < 1 or > 12 || year is < 2000 or > 2100) return OperationResult.Fail("Geçersiz dönem.");
        if (targets.Values.Any(v => v is < 0 or > 100_000_000)) return OperationResult.Fail("Hedef 0 ile 100.000.000 arasında olmalı.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var lineIds = await db.Lines.Select(l => l.Id).ToListAsync();
        var existing = await db.MonthlyTargets.Where(t => t.Year == year && t.Month == month).ToListAsync();
        var changes = new List<object>();

        foreach (var (lineId, value) in targets.Where(t => lineIds.Contains(t.Key)))
        {
            var row = existing.FirstOrDefault(t => t.LineId == lineId);
            var before = row?.TargetQuantity;
            if (before == value) continue;

            if (value is null)
            {
                db.MonthlyTargets.Remove(row!); // hedefi kaldırmak bir ayar değişikliği; üretim verisi değil
            }
            else if (row is null)
            {
                db.MonthlyTargets.Add(new MonthlyTarget { LineId = lineId, Year = year, Month = month, TargetQuantity = value.Value });
            }
            else
            {
                row.TargetQuantity = value.Value;
            }

            changes.Add(new { LineId = lineId, Before = before, After = value });
        }

        if (changes.Count == 0) return OperationResult.Ok();

        await db.SaveChangesAsync();
        await _audit.LogAsync(new AuditEntry(AuditAction.Updated, "MonthlyTarget", $"{year}-{month:00}", actor.UserId, actor.UserName,
            new { Changes = changes }));
        return OperationResult.Ok();
    }

    public async Task<IReadOnlyList<RecipientItem>> GetRecipientsAsync()
    {
        await _guard.RequireAsync(PermissionKeys.ProductionManage);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var recipients = await db.ReportRecipients.AsNoTracking().Include(r => r.Lines).OrderBy(r => r.FullName).ToListAsync();
        return recipients.Select(r => new RecipientItem(r.Id, r.FullName, r.Email, r.Title, r.ReceivesWeekly, r.ReceivesMonthly,
            r.IsActive, r.Lines.Select(l => l.LineId).ToList())).ToList();
    }

    public async Task<OperationResult> SaveRecipientAsync(RecipientEditModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (!model.ReceivesWeekly && !model.ReceivesMonthly) return OperationResult.Fail("En az bir rapor türü seçin (haftalık/aylık).");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var email = model.Email.Trim();
        if (await db.ReportRecipients.AnyAsync(r => r.Email == email && r.Id != model.Id))
        {
            return OperationResult.Fail($"'{email}' zaten alıcı listesinde.");
        }

        ReportRecipient recipient;
        if (model.Id is { } id)
        {
            recipient = await db.ReportRecipients.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == id)
                        ?? throw new InvalidOperationException("Alıcı bulunamadı.");
            recipient.Lines.Clear();
        }
        else
        {
            recipient = new ReportRecipient();
            db.ReportRecipients.Add(recipient);
        }

        recipient.FullName = model.FullName.Trim();
        recipient.Email = email;
        recipient.Title = string.IsNullOrWhiteSpace(model.Title) ? null : model.Title.Trim();
        recipient.ReceivesWeekly = model.ReceivesWeekly;
        recipient.ReceivesMonthly = model.ReceivesMonthly;

        var validLines = await db.Lines.Where(l => model.LineIds.Contains(l.Id)).Select(l => l.Id).ToListAsync();
        recipient.Lines.AddRange(validLines.Select(l => new ReportRecipientLine { LineId = l }));
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(model.Id is null ? AuditAction.Created : AuditAction.Updated, "ReportRecipient",
            recipient.Id.ToString(), actor.UserId, actor.UserName,
            new { recipient.FullName, recipient.Email, Weekly = recipient.ReceivesWeekly, Monthly = recipient.ReceivesMonthly, Lines = validLines }));
        return OperationResult.Ok();
    }

    public async Task<OperationResult> SetRecipientActiveAsync(int id, bool isActive)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var recipient = await db.ReportRecipients.FirstOrDefaultAsync(r => r.Id == id);
        if (recipient is null) return OperationResult.Fail("Alıcı bulunamadı.");
        if (recipient.IsActive == isActive) return OperationResult.Ok();

        recipient.IsActive = isActive;
        await db.SaveChangesAsync();
        await _audit.LogAsync(new AuditEntry(isActive ? AuditAction.Reactivated : AuditAction.Deactivated, "ReportRecipient",
            id.ToString(), actor.UserId, actor.UserName, new { recipient.Email }));
        return OperationResult.Ok();
    }

    public async Task<IReadOnlyList<DispatchItem>> GetRecentDispatchesAsync(int count = 10)
    {
        await _guard.RequireAsync(PermissionKeys.ProductionManage);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var rows = await db.ReportDispatches.AsNoTracking().OrderByDescending(d => d.Id).Take(count).ToListAsync();
        return rows.Select(d => new DispatchItem(_clock.ToLocal(d.SentAtUtc), d.PeriodType, d.PeriodStart, d.RecipientCount, d.IsManual)).ToList();
    }
}
