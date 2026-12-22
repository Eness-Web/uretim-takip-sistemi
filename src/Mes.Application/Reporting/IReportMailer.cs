using Mes.Application.Common;
using Mes.Domain.Production;

namespace Mes.Application.Reporting;

public sealed record EmailMessage(IReadOnlyList<string> To, string Subject, string HtmlBody);

/// <summary>E-posta gönderimi. Geliştirmede dosyaya yazar (gerçek e-posta gitmez), yayında SMTP.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

/// <summary>Rapor e-postasının HTML'ini üretir (ekranda önizleme için de kullanılır).</summary>
public interface IReportEmailBuilder
{
    string BuildHtml(Mes.Application.Production.ProductionReport report, string? recipientName = null,
        IReadOnlyList<Mes.Application.Production.PlanItem>? plan = null);

    string BuildSubject(ReportPeriod period);

    string BuildPlanHtml(IReadOnlyList<Mes.Application.Production.PlanItem> items, DateOnly from, DateOnly to, string? recipientName = null);

    string BuildPlanSubject(DateOnly from, DateOnly to);
}

/// <summary>Raporları alıcılara gönderir ve kaydını tutar.</summary>
public interface IReportMailer
{
    /// <summary>Elle gönderim (yönetici paneli). Yetki: production.manage.</summary>
    Task<OperationResult> SendNowAsync(ReportPeriod period);

    /// <summary>Zamanlayıcı için: dönem daha önce otomatik gönderilmediyse gönderir. Kullanıcı yetkisi sormaz.</summary>
    Task<bool> SendScheduledAsync(ReportPeriod period, CancellationToken ct = default);

    /// <summary>Önizleme: oturumdaki kullanıcının kendi yetkisiyle alacağı e-postanın HTML'i.</summary>
    Task<string> PreviewAsync(ReportPeriod period);

    /// <summary>Tarih aralığındaki üretim planını aktif alıcılara (kendi hatları) gönderir. Yetki: production.manage.</summary>
    Task<OperationResult> SendPlanAsync(DateOnly from, DateOnly to);
}
