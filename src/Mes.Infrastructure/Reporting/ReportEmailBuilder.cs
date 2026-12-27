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
    public int SendHour { get; set; } = 6;

    /// <summary>Zamanlayıcı açık mı? Kapalıysa raporlar sadece elle gönderilir.</summary>
    public bool SchedulerEnabled { get; set; } = true;
}

/// <summary>
/// Rapor e-postasının HTML'i: koyu zeminde başlık kartı, altında her hat için bir kart.
/// E-posta istemcileri CSS sınıflarını desteklemediği için stiller satır içi (inline) ve tablo tabanlı;
/// Outlook için zemin rengi bgcolor ile de verilir. Tüm metinler HtmlEncode ile kodlanır (XSS'e karşı).
/// </summary>
internal sealed class ReportEmailBuilder : IReportEmailBuilder
{
    private const string PageColor = "#020617";
    private const string CardColor = "#0f172a";
    private const string InnerColor = "#1e293b";
    private const string Border = "#334155";
    private const string Muted = "#94a3b8";
    private const string Lime = "#84cc16";

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private readonly ReportOptions _options;

    public ReportEmailBuilder(IOptions<ReportOptions> options) => _options = options.Value;

    public string BuildSubject(ReportPeriod period) =>
        $"{_options.CompanyName} — {TypeName(period)} Üretim Raporu | {Range(period.Start, period.End)}";

    public string BuildHtml(ProductionReport report, string? recipientName = null, IReadOnlyList<PlanItem>? plan = null)
    {
        var sb = new StringBuilder();
        var p = report.Period;
        Open(sb, $"{TypeName(p)} Üretim Raporu", $"{Range(p.Start, p.End)} ({p.Days} gün)", recipientName);

        foreach (var line in report.Lines)
        {
            var minutes = line.Reasons.Sum(r => r.Minutes);
            OpenCard(sb, line.Name);

            OpenInner(sb, "center");
            Figure(sb, "TOPLAM DURUŞ", $"{N(minutes)} dk", "#f87171", $"{N(line.Reasons.Sum(r => r.Count))} kez — {(minutes / 60).ToString("0.#", Tr)} saat");
            Figure(sb, "TOPLAM ÜRETİM", line.Kpi.GoodQuantity > 0 ? N(line.Kpi.GoodQuantity) : "—", "#60a5fa", "adet");
            CloseInner(sb);

            OpenInner(sb, "center");
            Figure(sb, "HEDEFE ULAŞMA", Pct(line.Kpi.TargetAttainment), "#34d399", "üretilen ÷ hedef");
            Figure(sb, "KULLANILABİLİRLİK", Pct(line.Kpi.Availability), "#60a5fa", "çalışma ÷ planlı süre");
            Figure(sb, "KALİTE", Pct(line.Kpi.Quality), "#a78bfa", "sağlam ÷ toplam");
            CloseInner(sb);

            if (line.Reasons.Count == 0)
            {
                OpenInner(sb, "center");
                sb.Append("<div style=\"font-size:13px;font-weight:700;color:#22c55e\">✓ Bu dönemde duruş kaydı yok!</div>");
                CloseInner(sb);
            }
            else
            {
                OpenInner(sb, "left");
                Caption(sb, "EN SIK DURUŞ NEDENLERİ");
                var rank = 1;
                Rows(sb, line.Reasons.OrderByDescending(r => r.Count).ThenByDescending(r => r.Minutes).Take(5)
                    .Select(r => ($"{rank++}. {r.Reason} ({N(r.Count)} kez)", $"{N(r.Minutes)} dk", "#f87171")));
                CloseInner(sb);
            }

            var ownPlan = plan?.Where(x => x.LineId == line.LineId).ToList() ?? [];
            if (ownPlan.Count > 0)
            {
                OpenInner(sb, "left");
                Caption(sb, "ÜRETİM PLANI");
                PlanRows(sb, ownPlan);
                CloseInner(sb);
            }

            CloseCard(sb);
        }

        Close(sb);
        return sb.ToString();
    }

    public string BuildPlanSubject(DateOnly from, DateOnly to) =>
        $"{_options.CompanyName} — Üretim Planı | {Range(from, to)}";

    public string BuildPlanHtml(IReadOnlyList<PlanItem> items, DateOnly from, DateOnly to, string? recipientName = null)
    {
        var sb = new StringBuilder();
        Open(sb, "Üretim Planı", Range(from, to), recipientName);
        foreach (var line in items.GroupBy(i => new { i.LineId, i.LineName }))
        {
            OpenCard(sb, line.Key.LineName);
            OpenInner(sb, "center");
            Figure(sb, "PLANLANAN ÜRETİM", N(line.Sum(i => (double)i.PlannedQuantity)), "#60a5fa", "adet");
            CloseInner(sb);
            OpenInner(sb, "left");
            PlanRows(sb, line);
            CloseInner(sb);
            CloseCard(sb);
        }

        Close(sb);
        return sb.ToString();
    }

    private static void PlanRows(StringBuilder sb, IEnumerable<PlanItem> items) =>
        Rows(sb, items.Select(i => (
            $"{(i.Kind == PlanKind.Daily ? $"{i.StartDate:dd.MM.yyyy}" : $"{i.WeekNumber}. Hafta ({i.StartDate:dd.MM} — {i.EndDate:dd.MM})")} · {i.ProductName}",
            $"{N(i.PlannedQuantity)} adet", "#60a5fa")));

    private void Open(StringBuilder sb, string title, string period, string? recipientName)
    {
        sb.Append("<!DOCTYPE html><html lang=\"tr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"></head>");
        sb.Append($"<body bgcolor=\"{PageColor}\" style=\"margin:0;padding:0;background:{PageColor};font-family:Segoe UI,Arial,sans-serif;color:#e2e8f0\">");
        sb.Append($"<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" bgcolor=\"{PageColor}\"><tr><td align=\"center\" style=\"padding:24px 12px\">");
        sb.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"max-width:560px;text-align:left\">");
        sb.Append($"<tr><td bgcolor=\"{CardColor}\" style=\"background:{CardColor};border:1px solid {Border};border-radius:14px;padding:20px 24px\">");
        sb.Append($"<div style=\"font-size:20px;font-weight:700;color:#ffffff\">{E(_options.CompanyName)}</div>");
        sb.Append($"<div style=\"font-size:14px;font-weight:700;color:{Lime};margin-top:4px\">{E(title)}</div>");
        sb.Append($"<div style=\"font-size:13px;color:{Muted};margin-top:4px\">📅 {E(period)}</div>");
        if (!string.IsNullOrWhiteSpace(recipientName))
        {
            sb.Append($"<div style=\"font-size:13px;color:#e2e8f0;margin-top:10px\">Merhaba {E(recipientName)},</div>");
        }

        sb.Append("</td></tr>");
    }

    private void Close(StringBuilder sb)
    {
        sb.Append($"<tr><td align=\"center\" style=\"padding:20px 8px 0;font-size:11px;color:{Muted}\">Bu e-posta {E(_options.CompanyName)} Üretim Takip Sistemi tarafından otomatik oluşturulmuştur.</td></tr>");
        sb.Append("</table></td></tr></table></body></html>");
    }

    private static void OpenCard(StringBuilder sb, string title)
    {
        sb.Append("<tr><td height=\"16\" style=\"height:16px;font-size:0;line-height:0\">&nbsp;</td></tr>");
        sb.Append($"<tr><td bgcolor=\"{CardColor}\" style=\"background:{CardColor};border:1px solid {Border};border-radius:14px;padding:18px 20px 8px\">");
        sb.Append($"<div style=\"font-size:16px;font-weight:700;color:{Lime};padding-bottom:8px;border-bottom:2px solid {Border};margin-bottom:12px\">{E(title.ToUpper(Tr))}</div>");
    }

    private static void CloseCard(StringBuilder sb) => sb.Append("</td></tr>");

    private static void OpenInner(StringBuilder sb, string align) =>
        sb.Append($"<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"margin-bottom:12px\"><tr><td align=\"{align}\" bgcolor=\"{InnerColor}\" style=\"background:{InnerColor};border-radius:10px;padding:14px\">");

    private static void CloseInner(StringBuilder sb) => sb.Append("</td></tr></table>");

    private static void Caption(StringBuilder sb, string text) =>
        sb.Append($"<div style=\"font-size:11px;color:{Muted};margin-bottom:6px\">{E(text)}</div>");

    private static void Figure(StringBuilder sb, string title, string value, string color, string sub) =>
        sb.Append($"<div style=\"padding:8px 0\"><div style=\"font-size:11px;color:{Muted}\">{E(title)}</div>" +
                  $"<div style=\"font-size:28px;font-weight:800;color:{color};margin:2px 0\">{E(value)}</div>" +
                  $"<div style=\"font-size:11px;color:{Muted}\">{E(sub)}</div></div>");

    private static void Rows(StringBuilder sb, IEnumerable<(string Text, string Value, string Color)> rows)
    {
        sb.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\">");
        foreach (var (text, value, color) in rows)
        {
            sb.Append($"<tr><td style=\"padding:6px 8px 6px 0;border-bottom:1px solid {Border};font-size:13px;color:#e2e8f0\">{E(text)}</td>" +
                      $"<td align=\"right\" style=\"padding:6px 0;border-bottom:1px solid {Border};font-size:13px;font-weight:700;color:{color};white-space:nowrap\">{E(value)}</td></tr>");
        }

        sb.Append("</table>");
    }

    private static string TypeName(ReportPeriod p) => p.Type == ReportPeriodType.Weekly ? "Haftalık" : "Aylık";

    private static string Range(DateOnly from, DateOnly to) => $"{from:dd.MM.yyyy} — {to:dd.MM.yyyy}";

    private static string E(string text) => WebUtility.HtmlEncode(text);

    private static string N(double value) => Math.Round(value).ToString("N0", Tr);

    private static string Pct(double? ratio) => ratio is { } r ? "%" + Math.Round(r * 100).ToString("0", Tr) : "—";
}
