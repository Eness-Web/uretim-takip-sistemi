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

    public async Task<IReadOnlyList<PlanItem>> GetPlanAsync(int year, int month)
    {
        await _guard.RequireAsync(PermissionKeys.ProductionManage);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var (first, last) = MonthRange(year, month);
        return await LoadPlanAsync(db, first, last);
    }

    /// <summary>Aralıkla kesişen plan satırları (ekran ve e-posta aynı sorguyu kullanır).</summary>
    internal static async Task<IReadOnlyList<PlanItem>> LoadPlanAsync(MesDbContext db, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        await db.PlanItems.AsNoTracking()
            .Where(p => p.StartDate <= to && p.EndDate >= from)
            .OrderBy(p => p.Line.SortOrder).ThenBy(p => p.StartDate).ThenBy(p => p.Id)
            .Select(p => new PlanItem(p.Id, p.LineId, p.Line.Name, p.Line.Color, p.Kind, p.WeekNumber, p.ProductName, p.PlannedQuantity,
                p.CapacityPerShift, p.StartDate, p.EndDate))
            .ToListAsync(ct);

    private static (DateOnly First, DateOnly Last) MonthRange(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return (first, first.AddMonths(1).AddDays(-1));
    }

    private static string N(long value) => value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));

    public async Task<OperationResult> SavePlanItemAsync(PlanEditModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        var name = model.ProductName?.Trim() ?? "";
        if (name.Length == 0) return OperationResult.Fail("Ürün adı zorunlu");
        if (name.Length > 100) return OperationResult.Fail("Ürün adı en fazla 100 karakter olabilir.");
        if (model.WeekNumber is < 1 or > 4) return OperationResult.Fail("Hafta 1 ile 4 arasında olmalı.");
        if (model.CapacityPerShift is < 0 or > 100_000_000) return OperationResult.Fail("Kapasite 0 ile 100.000.000 arasında olmalı.");
        if (model.PlannedQuantity is not (>= 1 and <= 100_000_000) || model.PlannedQuantity is not { } quantity)
        {
            return OperationResult.Fail("Planlanan miktarı yazın (1 ile 100.000.000 arasında).");
        }

        DateOnly start, end;
        if (model.Kind == PlanKind.Daily)
        {
            if (model.Day is not { } day) return OperationResult.Fail("Günlük plan için tarih seçin.");
            (start, end) = (day, day);
        }
        else
        {
            if (model.Month is < 1 or > 12 || model.Year is < 2000 or > 2100) return OperationResult.Fail("Geçersiz dönem.");
            (start, end) = ProductionPlanItem.WeekRange(model.Year, model.Month, model.WeekNumber);
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var line = await db.Lines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == model.LineId);
        if (line is null) return OperationResult.Fail("Hat bulunamadı.");

        // Plan aylık hedefle uyuşmalı: haftalık + günlük satırların toplamı hedefi aşamaz.
        var target = await db.MonthlyTargets.AsNoTracking()
            .Where(t => t.LineId == line.Id && t.Year == start.Year && t.Month == start.Month).Select(t => (int?)t.TargetQuantity).FirstOrDefaultAsync();
        if (target is not > 0) return OperationResult.Fail($"Önce {line.Name} için {start.Month:00}.{start.Year} aylık üretim hedefini girin.");

        var (first, last) = MonthRange(start.Year, start.Month);
        var planned = await db.PlanItems.Where(p => p.LineId == line.Id && p.Id != model.Id && p.StartDate >= first && p.StartDate <= last)
            .SumAsync(p => (long)p.PlannedQuantity);
        if (planned + quantity > target)
        {
            return OperationResult.Fail($"{line.Name} aylık hedefi {N(target.Value)} adet, planlanan {N(planned)}. En fazla {N(Math.Max(0, target.Value - planned))} adet girebilirsiniz.");
        }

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

        var before = model.Id is null ? null : new { item.Kind, item.ProductName, item.PlannedQuantity, item.CapacityPerShift, item.StartDate, item.EndDate };
        item.LineId = model.LineId;
        item.Kind = model.Kind;
        item.WeekNumber = ProductionPlanItem.WeekOf(start);
        item.PlannedQuantity = quantity;
        item.ProductName = name;
        item.CapacityPerShift = model.CapacityPerShift;
        item.StartDate = start;
        item.EndDate = end;
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(model.Id is null ? AuditAction.Created : AuditAction.Updated, "PlanItem", item.Id.ToString(),
            actor.UserId, actor.UserName,
            new { Before = before, After = new { item.LineId, item.Kind, item.ProductName, item.PlannedQuantity, item.CapacityPerShift, item.StartDate, item.EndDate } }));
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
            new { item.LineId, item.Kind, item.StartDate, item.ProductName, item.PlannedQuantity }));
        return OperationResult.Ok();
    }

    public async Task<OperationResult> DeleteRecipientAsync(int id)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var recipient = await db.ReportRecipients.FirstOrDefaultAsync(r => r.Id == id);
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
        var lines = await db.Lines.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name);
        var existing = await db.MonthlyTargets.Where(t => t.Year == year && t.Month == month).ToListAsync();
        var changes = new List<object>();

        // Hedef, girilmiş planın altına indirilemez (plan ile hedef hep uyuşsun).
        var (first, last) = MonthRange(year, month);
        var planned = (await db.PlanItems.AsNoTracking().Where(p => p.StartDate >= first && p.StartDate <= last)
            .Select(p => new { p.LineId, p.PlannedQuantity }).ToListAsync()).GroupBy(p => p.LineId).ToDictionary(g => g.Key, g => g.Sum(p => (long)p.PlannedQuantity));
        foreach (var (lineId, value) in targets.Where(t => lines.ContainsKey(t.Key)))
        {
            if (planned.TryGetValue(lineId, out var sum) && (value ?? 0) < sum)
            {
                return OperationResult.Fail($"{lines[lineId]} için {N(sum)} adet plan girilmiş; hedef bunun altına inemez. Önce planı azaltın.");
            }
        }

        foreach (var (lineId, value) in targets.Where(t => lines.ContainsKey(t.Key)))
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
        var recipients = await db.ReportRecipients.AsNoTracking().OrderBy(r => r.FullName).ToListAsync();
        var users = (await LoadRecipientUsersAsync(db)).ToDictionary(u => u.Id);
        return recipients.Select(r =>
        {
            var user = r.UserId is { } id ? users.GetValueOrDefault(id) : null;
            return new RecipientItem(r.Id, user?.FullName ?? r.FullName, r.Email, r.ReceivesWeekly, r.ReceivesMonthly, r.IsActive, user);
        }).ToList();
    }

    public async Task<IReadOnlyList<RecipientUser>> GetRecipientUsersAsync()
    {
        await _guard.RequireAsync(PermissionKeys.ProductionManage);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await LoadRecipientUsersAsync(db);
    }

    /// <summary>Aktif, reports.view yetkisi olan ve en az bir erişim alanı bulunan kullanıcılar.</summary>
    private static async Task<IReadOnlyList<RecipientUser>> LoadRecipientUsersAsync(MesDbContext db)
    {
        var rows = await (from u in db.Users.AsNoTracking()
                          join ur in db.UserRoles on u.Id equals ur.UserId
                          join role in db.Roles on ur.RoleId equals role.Id
                          join rp in db.RolePermissions on role.Id equals rp.RoleId
                          join p in db.Permissions on rp.PermissionId equals p.Id
                          where u.IsActive && p.Key == PermissionKeys.ReportsView
                          select new { u.Id, u.FullName, u.Email, Role = role.Name }).ToListAsync();
        var grants = (await db.UserAccessGrants.AsNoTracking().ToListAsync()).ToLookup(g => g.UserId);
        var lines = await db.Lines.AsNoTracking().Include(l => l.Machines).OrderBy(l => l.SortOrder).ToListAsync();

        return rows.GroupBy(r => r.Id)
            .Select(g => (User: g.First(), Scope: UserAccessService.ToScope(grants[g.Key])))
            .Where(x => !x.Scope.IsEmpty)
            .Select(x => new RecipientUser(x.User.Id, x.User.FullName, x.User.Role ?? "", x.User.Email, Describe(x.Scope, lines)))
            .OrderBy(u => u.FullName)
            .ToList();
    }

    private static string Describe(AccessScope scope, IReadOnlyList<ProductionLine> lines) => scope.IsPlantWide
        ? "Tüm fabrika"
        : string.Join(", ", lines.Where(l => scope.LineIds.Contains(l.Id)).Select(l => l.Name)
            .Concat(lines.SelectMany(l => l.Machines.Where(m => scope.MachineIds.Contains(m.Id)).Select(m => $"{l.Name} {m.Name}"))));

    public async Task<OperationResult> SaveRecipientAsync(RecipientEditModel model)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (!model.ReceivesWeekly && !model.ReceivesMonthly) return OperationResult.Fail("En az bir rapor türü seçin (haftalık/aylık).");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var email = model.Email?.Trim() ?? "";
        if (email.Length is 0 or > 256 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)
            || !System.Net.Mail.MailAddress.TryCreate(email, out _))
        {
            return OperationResult.Fail("Geçerli bir e-posta girin.");
        }

        var user = (await LoadRecipientUsersAsync(db)).FirstOrDefault(u => u.Id == model.UserId);
        if (user is null) return OperationResult.Fail("Kullanıcı seçin. Rapor yetkisi veya erişim alanı olmayan kullanıcı alıcı olamaz.");
        if (await db.ReportRecipients.AnyAsync(r => r.Email == email && r.Id != model.Id))
        {
            return OperationResult.Fail($"'{email}' zaten alıcı listesinde.");
        }

        ReportRecipient recipient;
        if (model.Id is { } id)
        {
            recipient = await db.ReportRecipients.FirstOrDefaultAsync(r => r.Id == id)
                        ?? throw new InvalidOperationException("Alıcı bulunamadı.");
        }
        else
        {
            recipient = new ReportRecipient();
            db.ReportRecipients.Add(recipient);
        }

        recipient.UserId = user.Id;
        recipient.FullName = user.FullName;
        recipient.Email = email;
        recipient.ReceivesWeekly = model.ReceivesWeekly;
        recipient.ReceivesMonthly = model.ReceivesMonthly;
        await db.SaveChangesAsync();

        await _audit.LogAsync(new AuditEntry(model.Id is null ? AuditAction.Created : AuditAction.Updated, "ReportRecipient",
            recipient.Id.ToString(), actor.UserId, actor.UserName,
            new { recipient.FullName, recipient.Email, Weekly = recipient.ReceivesWeekly, Monthly = recipient.ReceivesMonthly, user.RoleName, Scope = user.ScopeText }));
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
