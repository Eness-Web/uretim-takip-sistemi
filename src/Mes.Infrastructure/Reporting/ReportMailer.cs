using Mes.Application.Auditing;
using Mes.Application.Common;
using Mes.Application.Reporting;
using Mes.Domain.Auditing;
using Mes.Domain.Authorization;
using Mes.Domain.Production;
using Mes.Infrastructure.Authorization;
using Mes.Infrastructure.Persistence;
using Mes.Infrastructure.Production;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Mes.Infrastructure.Reporting;

internal sealed class ReportMailer : IReportMailer
{
    private readonly IDbContextFactory<MesDbContext> _dbFactory;
    private readonly ProductionReportBuilder _reports;
    private readonly IReportEmailBuilder _html;
    private readonly IEmailSender _email;
    private readonly IAuditLogger _audit;
    private readonly IPlantClock _clock;
    private readonly PermissionGuard _guard;
    private readonly ILogger<ReportMailer> _logger;

    public ReportMailer(
        IDbContextFactory<MesDbContext> dbFactory,
        ProductionReportBuilder reports,
        IReportEmailBuilder html,
        IEmailSender email,
        IAuditLogger audit,
        IPlantClock clock,
        PermissionGuard guard,
        ILogger<ReportMailer> logger)
    {
        _dbFactory = dbFactory;
        _reports = reports;
        _html = html;
        _email = email;
        _audit = audit;
        _clock = clock;
        _guard = guard;
        _logger = logger;
    }

    public async Task<OperationResult> SendNowAsync(ReportPeriod period)
    {
        // Elle gönderim oturumdaki kullanıcının yetkisini sorar; zamanlayıcı (SendScheduledAsync) guard'ı hiç çağırmaz.
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        try
        {
            var count = await SendAsync(period, manual: true, actor.UserId, actor.UserName, CancellationToken.None);
            return count == 0
                ? OperationResult.Fail("Bu rapor türünü alan aktif alıcı yok.")
                : OperationResult.Ok();
        }
        catch (Exception ex) when (ex is System.Net.Mail.SmtpException or IOException or InvalidOperationException)
        {
            _logger.LogError(ex, "Rapor gönderilemedi");
            return OperationResult.Fail("Rapor gönderilemedi. E-posta ayarlarını kontrol edin.");
        }
    }

    public async Task<bool> SendScheduledAsync(ReportPeriod period, CancellationToken ct = default)
    {
        await using (var db = await _dbFactory.CreateDbContextAsync(ct))
        {
            if (await db.ReportDispatches.AnyAsync(d => d.AutoKey == ReportDispatch.KeyFor(period), ct))
            {
                return false;
            }
        }

        await SendAsync(period, manual: false, null, "Zamanlayıcı", ct);
        return true;
    }

    public async Task<string> PreviewAsync(ReportPeriod period)
    {
        await _guard.RequireAsync(PermissionKeys.ReportsView);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var report = await _reports.BuildAsync(db, period, null, null);
        return _html.BuildHtml(report, "Örnek Alıcı");
    }

    public async Task<OperationResult> SendPlanAsync(DateOnly from, DateOnly to)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (to < from) return OperationResult.Fail("Bitiş tarihi başlangıçtan önce olamaz.");
        if (to.DayNumber - from.DayNumber > 366) return OperationResult.Fail("En fazla bir yıllık plan gönderilebilir.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var recipients = await db.ReportRecipients.AsNoTracking().Include(r => r.Lines).Where(r => r.IsActive).ToListAsync();
        if (recipients.Count == 0) return OperationResult.Fail("Aktif alıcı yok.");

        // Tarihi olmayan satırlar her zaman, tarihli satırlar aralıkla kesişiyorsa gönderilir.
        var items = await db.PlanItems.AsNoTracking()
            .Where(p => (p.StartDate == null || p.StartDate <= to) && (p.EndDate == null || p.EndDate >= from))
            .OrderBy(p => p.Line.SortOrder).ThenBy(p => p.WeekNumber).ThenBy(p => p.Id)
            .Select(p => new Mes.Application.Production.PlanItem(p.Id, p.LineId, p.Line.Name, p.Line.Color, p.WeekNumber, p.ProductName,
                p.CapacityPerShift, p.StartDate, p.EndDate))
            .ToListAsync();
        if (items.Count == 0) return OperationResult.Fail("Bu tarih aralığında plan yok.");

        try
        {
            foreach (var group in recipients.GroupBy(r => string.Join(",", r.Lines.Select(l => l.LineId).Order())))
            {
                var lineIds = group.First().Lines.Select(l => l.LineId).ToHashSet();
                var own = items.Where(i => lineIds.Count == 0 || lineIds.Contains(i.LineId)).ToList();
                if (own.Count == 0) continue;
                var name = group.Count() == 1 ? group.First().FullName : null;
                await _email.SendAsync(new EmailMessage(group.Select(r => r.Email).ToList(), _html.BuildPlanSubject(from, to), _html.BuildPlanHtml(own, from, to, name)));
            }
        }
        catch (Exception ex) when (ex is System.Net.Mail.SmtpException or IOException or InvalidOperationException)
        {
            _logger.LogError(ex, "Üretim planı gönderilemedi");
            return OperationResult.Fail("Plan gönderilemedi. E-posta ayarlarını kontrol edin.");
        }

        await _audit.LogAsync(new AuditEntry(AuditAction.ReportSent, "ProductionPlan", $"{from:yyyy-MM-dd}/{to:yyyy-MM-dd}", actor.UserId, actor.UserName,
            new { Items = items.Count, Recipients = recipients.Select(r => r.Email).ToList() }));
        return OperationResult.Ok();
    }

    /// <summary>
    /// Alıcıları hat seçimlerine göre gruplar: aynı hatları isteyenler tek e-posta alır (BCC).
    /// Gönderim kaydı (ReportDispatch) ve audit log yazar. Gönderilen alıcı sayısını döner.
    /// </summary>
    private async Task<int> SendAsync(ReportPeriod period, bool manual, Guid? actorId, string actorName, CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var recipients = await db.ReportRecipients.AsNoTracking().Include(r => r.Lines)
            .Where(r => r.IsActive && (period.Type == ReportPeriodType.Weekly ? r.ReceivesWeekly : r.ReceivesMonthly))
            .ToListAsync(ct);

        if (recipients.Count == 0)
        {
            return 0;
        }

        var groups = recipients.GroupBy(r => string.Join(",", r.Lines.Select(l => l.LineId).Order()));
        foreach (var group in groups)
        {
            var lineIds = group.First().Lines.Select(l => l.LineId).ToList();
            var report = await _reports.BuildAsync(db, period, null, lineIds);
            var name = group.Count() == 1 ? group.First().FullName : null;
            await _email.SendAsync(new EmailMessage(group.Select(r => r.Email).ToList(), _html.BuildSubject(period), _html.BuildHtml(report, name)), ct);
        }

        db.ReportDispatches.Add(new ReportDispatch
        {
            PeriodType = period.Type,
            PeriodStart = period.Start,
            SentAtUtc = _clock.UtcNow,
            RecipientCount = recipients.Count,
            IsManual = manual,
            AutoKey = manual ? null : ReportDispatch.KeyFor(period)
        });
        await db.SaveChangesAsync(ct);

        await _audit.LogAsync(new AuditEntry(AuditAction.ReportSent, "Report", ReportDispatch.KeyFor(period), actorId, actorName,
            new { Period = $"{period.Start:yyyy-MM-dd} / {period.End:yyyy-MM-dd}", Recipients = recipients.Select(r => r.Email).ToList(), Manual = manual }), ct);
        return recipients.Count;
    }
}
