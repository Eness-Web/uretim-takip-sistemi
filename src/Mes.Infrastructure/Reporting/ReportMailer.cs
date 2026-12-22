using Mes.Application.Auditing;
using Mes.Application.Authorization;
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
    private readonly IPermissionService _permissions;
    private readonly IUserAccessService _access;
    private readonly ILogger<ReportMailer> _logger;

    public ReportMailer(
        IDbContextFactory<MesDbContext> dbFactory,
        ProductionReportBuilder reports,
        IReportEmailBuilder html,
        IEmailSender email,
        IAuditLogger audit,
        IPlantClock clock,
        PermissionGuard guard,
        IPermissionService permissions,
        IUserAccessService access,
        ILogger<ReportMailer> logger)
    {
        _dbFactory = dbFactory;
        _reports = reports;
        _html = html;
        _email = email;
        _audit = audit;
        _clock = clock;
        _guard = guard;
        _permissions = permissions;
        _access = access;
        _logger = logger;
    }

    public EmailStatus Status => _email.Status;

    public async Task<OperationResult> SendTestAsync(string? to)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        var status = _email.Status;
        if (!status.IsLive) return OperationResult.Fail("Gerçek gönderim kapalı; önce SMTP ayarlarını girin.");
        if (status.Problem is not null) return OperationResult.Fail(status.Problem);
        to = to?.Trim() ?? "";
        if (!System.Net.Mail.MailAddress.TryCreate(to, out var address) || address.Address != to) return OperationResult.Fail("Geçerli bir e-posta adresi yazın.");

        try
        {
            await _email.SendAsync(new EmailMessage([to], "Üretim Takip Sistemi — deneme e-postası",
                "<p>E-posta ayarları çalışıyor. Raporlar bu adresten gönderilecek.</p>"));
        }
        catch (Exception ex) when (ex is System.Net.Mail.SmtpException or IOException or InvalidOperationException)
        {
            _logger.LogError(ex, "Deneme e-postası gönderilemedi");
            return OperationResult.Fail(ex.InnerException is System.Net.Sockets.SocketException
                ? "SMTP sunucusuna bağlanılamadı. Sunucu adını ve portu kontrol edin."
                : "Sunucu e-postayı kabul etmedi. API anahtarını (şifreyi) ve gönderen alan adının doğrulandığını kontrol edin.");
        }

        await _audit.LogAsync(new AuditEntry(AuditAction.ReportSent, "EmailTest", "smtp", actor.UserId, actor.UserName, new { status.From, To = to }));
        return OperationResult.Ok();
    }

    public async Task<OperationResult> SendNowAsync(ReportPeriod period)
    {
        // Elle gönderim oturumdaki kullanıcının yetkisini sorar; zamanlayıcı (SendScheduledAsync) guard'ı hiç çağırmaz.
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);

        try
        {
            var (sent, failed) = await SendAsync(period, manual: true, actor.UserId, actor.UserName, CancellationToken.None);
            return Result(sent, failed, "Bu raporu alabilecek aktif alıcı yok.");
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

        var (sent, _) = await SendAsync(period, manual: false, null, "Zamanlayıcı", ct);
        return sent.Count > 0;
    }

    public async Task<string> PreviewAsync(ReportPeriod period)
    {
        await _guard.RequireAsync(PermissionKeys.ReportsView);

        await using var db = await _dbFactory.CreateDbContextAsync();
        var report = await _reports.BuildAsync(db, period, null, null, await _access.GetCurrentAsync());
        return _html.BuildHtml(report, "Örnek Alıcı");
    }

    public async Task<OperationResult> SendPlanAsync(DateOnly from, DateOnly to)
    {
        var actor = await _guard.GetActorAsync();
        if (!await _guard.HasAsync(actor, PermissionKeys.ProductionManage)) return OperationResult.Fail(PermissionGuard.DeniedMessage);
        if (to < from) return OperationResult.Fail("Bitiş tarihi başlangıçtan önce olamaz.");
        if (to.DayNumber - from.DayNumber > 366) return OperationResult.Fail("En fazla bir yıllık plan gönderilebilir.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var recipients = await LoadRecipientsAsync(db, r => true);
        if (recipients.Count == 0) return OperationResult.Fail("Raporu alabilecek aktif alıcı yok.");

        var items = await ProductionSettingsService.LoadPlanAsync(db, from, to);
        if (items.Count == 0) return OperationResult.Fail("Bu tarih aralığında plan yok.");

        var (sent, failed) = await SendEachAsync(recipients, r =>
        {
            var own = items.Where(i => r.Scope.CanSeeLine(i.LineId)).ToList(); // herkes sadece kendi hattının planını alır
            return Task.FromResult(own.Count == 0 ? null
                : new EmailMessage([r.Email], _html.BuildPlanSubject(from, to), _html.BuildPlanHtml(own, from, to, r.Name)));
        }, CancellationToken.None);
        if (sent.Count == 0) return Result(sent, failed, "Bu plandaki hatları görebilen alıcı yok.");

        await _audit.LogAsync(new AuditEntry(AuditAction.ReportSent, "ProductionPlan", $"{from:yyyy-MM-dd}/{to:yyyy-MM-dd}", actor.UserId, actor.UserName,
            new { Items = items.Count, Recipients = sent, Failed = failed }));
        return Result(sent, failed, "");
    }

    private sealed record Recipient(string Email, string Name, AccessScope Scope);

    /// <summary>
    /// Aktif alıcılar, bağlı oldukları kullanıcının BUGÜNKÜ yetkisiyle. Kullanıcısı olmayan, pasife alınmış,
    /// rapor yetkisi kaldırılmış ya da erişim alanı olmayan alıcıya hiçbir şey gönderilmez.
    /// </summary>
    private async Task<List<Recipient>> LoadRecipientsAsync(MesDbContext db, Func<ReportRecipient, bool> filter, CancellationToken ct = default)
    {
        var rows = await (from r in db.ReportRecipients.AsNoTracking()
                          join u in db.Users on r.UserId equals u.Id
                          where r.IsActive
                          orderby r.Id
                          select new { Recipient = r, u.FullName }).ToListAsync(ct);
        var result = new List<Recipient>();
        foreach (var row in rows.Where(x => filter(x.Recipient)))
        {
            var userId = row.Recipient.UserId!.Value;
            if (!await _permissions.HasPermissionAsync(userId, PermissionKeys.ReportsView, ct)) continue;
            var scope = await _access.GetAsync(userId);
            if (!scope.IsEmpty) result.Add(new Recipient(row.Recipient.Email, row.FullName, scope));
        }

        return result;
    }

    /// <summary>Alıcılara tek tek gönderir; bir adres hata verirse diğerleri yine de alır. Mesaj null ise o alıcı atlanır.</summary>
    private async Task<(List<string> Sent, List<string> Failed)> SendEachAsync(
        IEnumerable<Recipient> recipients, Func<Recipient, Task<EmailMessage?>> build, CancellationToken ct)
    {
        var sent = new List<string>();
        var failed = new List<string>();
        foreach (var recipient in recipients)
        {
            if (await build(recipient) is not { } message) continue;
            try
            {
                await _email.SendAsync(message, ct);
                sent.Add(recipient.Email);
            }
            catch (Exception ex) when (ex is System.Net.Mail.SmtpException or IOException or InvalidOperationException or FormatException)
            {
                _logger.LogError(ex, "E-posta gönderilemedi: {Email}", recipient.Email);
                failed.Add(recipient.Email);
            }
        }

        return (sent, failed);
    }

    private static OperationResult Result(List<string> sent, List<string> failed, string nobody) =>
        failed.Count > 0
            ? OperationResult.Fail(sent.Count == 0
                ? "Gönderilemedi. E-posta ayarlarını kontrol edin."
                : $"{sent.Count} alıcıya gönderildi, şu adreslere gönderilemedi: {string.Join(", ", failed)}")
            : sent.Count == 0 ? OperationResult.Fail(nobody) : OperationResult.Ok();

    /// <summary>
    /// Her alıcıya kendi erişim alanına göre hazırlanmış raporu gönderir (dönemin planı da eklenir).
    /// En az bir e-posta gittiyse gönderim kaydı (ReportDispatch) ve audit log yazar.
    /// </summary>
    private async Task<(List<string> Sent, List<string> Failed)> SendAsync(ReportPeriod period, bool manual, Guid? actorId, string actorName, CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var recipients = await LoadRecipientsAsync(db, r => period.Type == ReportPeriodType.Weekly ? r.ReceivesWeekly : r.ReceivesMonthly, ct);
        var plan = await ProductionSettingsService.LoadPlanAsync(db, period.Start, period.End, ct);

        var (sent, failed) = await SendEachAsync(recipients, async r =>
        {
            var report = await _reports.BuildAsync(db, period, null, null, r.Scope);
            var ownPlan = plan.Where(p => r.Scope.CanSeeLine(p.LineId)).ToList();
            return new EmailMessage([r.Email], _html.BuildSubject(period), _html.BuildHtml(report, r.Name, ownPlan));
        }, ct);
        if (sent.Count == 0) return (sent, failed);

        db.ReportDispatches.Add(new ReportDispatch
        {
            PeriodType = period.Type,
            PeriodStart = period.Start,
            SentAtUtc = _clock.UtcNow,
            RecipientCount = sent.Count,
            IsManual = manual,
            AutoKey = manual ? null : ReportDispatch.KeyFor(period)
        });
        await db.SaveChangesAsync(ct);

        await _audit.LogAsync(new AuditEntry(AuditAction.ReportSent, "Report", ReportDispatch.KeyFor(period), actorId, actorName,
            new { Period = $"{period.Start:yyyy-MM-dd} / {period.End:yyyy-MM-dd}", Recipients = sent, Failed = failed, Manual = manual }), ct);
        return (sent, failed);
    }
}
