using System.Globalization;
using System.Net;
using System.Text;
using Mes.Application.Production;
using Mes.Application.Reporting;
using Mes.Domain.Production;
using Microsoft.Extensions.Options;

namespace Mes.Infrastructure.Reporting;

public sealed class ReportOptions
{
    public const string SectionName = "Reporting";

    /// <summary>E-postada görünen şirket adı (anonim demo: yer tutucu).</summary>
    public string CompanyName { get; set; } = "Şirket İsmi";

    /// <summary>Otomatik raporların gönderileceği yerel saat (Pazartesi haftalık, ayın 1'i aylık).</summary>
    public int SendHour { get; set; } = 7;

    /// <summary>Zamanlayıcı açık mı? Kapalıysa raporlar sadece elle gönderilir.</summary>
    public bool SchedulerEnabled { get; set; } = true;
}

/// <summary>
/// Rapor e-postasının HTML'i. E-posta istemcileri CSS sınıflarını desteklemediği için
/// stiller satır içi (inline) ve tablo tabanlı. Tüm metinler HtmlEncode ile kodlanır (XSS'e karşı).
/// </summary>
internal sealed class ReportEmailBuilder : IReportEmailBuilder
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private readonly ReportOptions _options;

    public ReportEmailBuilder(IOptions<ReportOptions> options) => _options = options.Value;

    public string BuildSubject(ReportPeriod period) =>
        $"{_options.CompanyName} · {(period.Type == ReportPeriodType.Weekly ? "Haftalık" : "Aylık")} Üretim Raporu · {PeriodText(period)}";

    public string BuildHtml(ProductionReport report, string? recipientName = null)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"tr\"><body style=\"margin:0;padding:24px;background:#f1f5f9;font-family:Segoe UI,Arial,sans-serif;color:#0f172a\">");
        sb.Append("<table role=\"presentation\" width=\"100%\" style=\"max-width:720px;margin:0 auto;background:#ffffff;border-radius:12px;border-collapse:separate;padding:24px\">");

        sb.Append("<tr><td>");
        sb.Append($"<div style=\"font-size:12px;color:#64748b\">{E(_options.CompanyName)} · Üretim Takip Sistemi</div>");
        sb.Append($"<h1 style=\"font-size:22px;margin:4px 0 2px\">{(report.Period.Type == ReportPeriodType.Weekly ? "Haftalık" : "Aylık")} Üretim Raporu</h1>");
        sb.Append($"<div style=\"color:#475569\">{E(PeriodText(report.Period))}</div>");
        if (!string.IsNullOrWhiteSpace(recipientName))
        {
            sb.Append($"<p style=\"margin:16px 0 0\">Merhaba {E(recipientName)},</p>");
        }

        sb.Append("</td></tr>");

        // Özet kutuları
        var t = report.Total;
        sb.Append("<tr><td style=\"padding-top:16px\"><table role=\"presentation\" width=\"100%\"><tr>");
        Box(sb, "Sağlam üretim", N(t.GoodQuantity), $"Hedef: {N(t.TargetQuantity)}");
        Box(sb, "Hedefe ulaşma", P(t.TargetAttainment), $"Fire: {N(t.ScrapQuantity)}");
        Box(sb, "Toplam duruş", $"{N(t.DowntimeMinutes)} dk", $"{report.DowntimeCount} duruş");
        sb.Append("</tr></table></td></tr>");

        // Hat tablosu
        sb.Append("<tr><td style=\"padding-top:20px\"><h2 style=\"font-size:16px;margin:0 0 8px\">Hatlar</h2>");
        sb.Append("<table width=\"100%\" style=\"border-collapse:collapse;font-size:13px\">");
        sb.Append(Row(true, "Hat", "Verim", "Sağlam", "Fire", "Hedef", "Ulaşma", "Kalite", "Duruş (dk)"));
        foreach (var line in report.Lines)
        {
            var k = line.Kpi;
            sb.Append(Row(false,
                $"<span style=\"display:inline-block;width:8px;height:8px;border-radius:4px;background:{E(line.Color)};margin-right:6px\"></span>{E(line.Name)}",
                P(line.Efficiency), N(k.GoodQuantity), N(k.ScrapQuantity), N(k.TargetQuantity), P(k.TargetAttainment),
                P(k.Quality), N(k.DowntimeMinutes), encodeFirst: false));
        }

        sb.Append("</table></td></tr>");

        // Duruş nedenleri
        sb.Append("<tr><td style=\"padding-top:20px\"><h2 style=\"font-size:16px;margin:0 0 8px\">En çok duruş nedenleri</h2>");
        if (report.Reasons.Count == 0)
        {
            sb.Append("<p style=\"color:#16a34a\">Bu dönemde duruş yok.</p>");
        }
        else
        {
            sb.Append("<table width=\"100%\" style=\"border-collapse:collapse;font-size:13px\">");
            sb.Append(Row(true, "Neden", "Tür", "Adet", "Süre (dk)"));
            foreach (var r in report.Reasons.Take(5))
            {
                sb.Append(Row(false, r.Reason, r.Category == DowntimeCategory.Planned ? "Planlı" : "Plansız", N(r.Count), N(r.Minutes)));
            }

            sb.Append("</table>");
        }

        sb.Append("</td></tr>");
        sb.Append("<tr><td style=\"padding-top:24px;font-size:11px;color:#94a3b8\">Bu e-posta Üretim Takip Sistemi tarafından otomatik oluşturuldu. Veriler demo amaçlıdır.</td></tr>");
        sb.Append("</table></body></html>");
        return sb.ToString();
    }

    public string BuildPlanSubject(DateOnly from, DateOnly to) =>
        $"{_options.CompanyName} · Üretim Planı · {from.ToString("d MMM", Tr)} – {to.ToString("d MMM yyyy", Tr)}";

    public string BuildPlanHtml(IReadOnlyList<PlanItem> items, DateOnly from, DateOnly to, string? recipientName = null)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"tr\"><body style=\"margin:0;padding:24px;background:#f1f5f9;font-family:Segoe UI,Arial,sans-serif;color:#0f172a\">");
        sb.Append("<table role=\"presentation\" width=\"100%\" style=\"max-width:720px;margin:0 auto;background:#ffffff;border-radius:12px;border-collapse:separate;padding:24px\"><tr><td>");
        sb.Append($"<div style=\"font-size:12px;color:#64748b\">{E(_options.CompanyName)} · Üretim Takip Sistemi</div>");
        sb.Append("<h1 style=\"font-size:22px;margin:4px 0 2px\">Üretim Planı</h1>");
        sb.Append($"<div style=\"color:#475569\">{E(from.ToString("d MMMM yyyy", Tr))} – {E(to.ToString("d MMMM yyyy", Tr))}</div>");
        if (!string.IsNullOrWhiteSpace(recipientName))
        {
            sb.Append($"<p style=\"margin:16px 0 0\">Merhaba {E(recipientName)},</p>");
        }

        foreach (var line in items.GroupBy(i => new { i.LineName, i.Color }))
        {
            sb.Append($"<h2 style=\"font-size:16px;margin:20px 0 8px;color:{E(line.Key.Color)}\">{E(line.Key.LineName)}</h2>");
            sb.Append("<table width=\"100%\" style=\"border-collapse:collapse;font-size:13px\">");
            sb.Append(Row(true, "Hafta", "Ürün", "Vardiya kapasitesi", "Tarih aralığı"));
            foreach (var i in line)
            {
                var range = i.StartDate is { } s && i.EndDate is { } e ? $"{s:dd.MM.yyyy} — {e:dd.MM.yyyy}" : "—";
                sb.Append(Row(false, $"{i.WeekNumber}. Hafta", i.ProductName, i.CapacityPerShift > 0 ? $"{N(i.CapacityPerShift)} adet" : "—", range));
            }

            sb.Append("</table>");
        }

        sb.Append("<p style=\"padding-top:24px;font-size:11px;color:#94a3b8\">Bu e-posta Üretim Takip Sistemi tarafından oluşturuldu. Veriler demo amaçlıdır.</p>");
        sb.Append("</td></tr></table></body></html>");
        return sb.ToString();
    }

    private static void Box(StringBuilder sb, string title, string value, string sub) =>
        sb.Append($"<td style=\"padding:4px\"><div style=\"border:1px solid #e2e8f0;border-radius:10px;padding:12px\">" +
                  $"<div style=\"font-size:12px;color:#64748b\">{E(title)}</div>" +
                  $"<div style=\"font-size:22px;font-weight:700;margin:2px 0\">{E(value)}</div>" +
                  $"<div style=\"font-size:12px;color:#64748b\">{E(sub)}</div></div></td>");

    private static string Row(bool header, params string[] cells) => Row(header, true, cells);

    private static string Row(bool header, string first, string c2, string c3, string c4, string c5, string c6, string c7, string c8, bool encodeFirst) =>
        Row(header, encodeFirst, first, c2, c3, c4, c5, c6, c7, c8);

    private static string Row(bool header, bool encodeFirst, params string[] cells)
    {
        var tag = header ? "th" : "td";
        var style = header
            ? "text-align:left;padding:8px;background:#f8fafc;color:#475569;font-weight:600;border-bottom:1px solid #e2e8f0"
            : "padding:8px;border-bottom:1px solid #f1f5f9";
        var sb = new StringBuilder("<tr>");
        for (var i = 0; i < cells.Length; i++)
        {
            var content = i == 0 && !encodeFirst ? cells[i] : E(cells[i]);
            sb.Append($"<{tag} style=\"{style}\">{content}</{tag}>");
        }

        return sb.Append("</tr>").ToString();
    }

    private static string PeriodText(ReportPeriod p) => p.Type == ReportPeriodType.Monthly
        ? p.Start.ToString("MMMM yyyy", Tr)
        : $"{p.Start.ToString("d MMM", Tr)} – {p.End.ToString("d MMM yyyy", Tr)}";

    private static string E(string text) => WebUtility.HtmlEncode(text);

    private static string N(double value) => Math.Round(value).ToString("N0", Tr);

    private static string P(double? ratio) => ratio is { } r ? "%" + (r * 100).ToString("0.0", Tr) : "—";
}
