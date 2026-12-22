using Mes.Domain.Production;

namespace Mes.Web.Display;

/// <summary>
/// Eski uygulamadaki renk/durum sınıflarının (Tailwind) tek yerde toplanmış hâli.
/// Tailwind bu dosyayı da tarar (Styles/tailwind.css → @source "../Display"), bu yüzden sınıf adları tam yazılmalı.
/// </summary>
public static class Tw
{
    public static string EffText(double? ratio) => ratio switch
    {
        null => "text-slate-600",
        >= 0.9 => "text-lime-400",
        >= 0.75 => "text-orange-400",
        _ => "text-red-400"
    };

    public static string EffBg(double? ratio) => ratio switch
    {
        >= 0.9 => "bg-lime-500",
        >= 0.75 => "bg-orange-400",
        _ => "bg-red-500"
    };

    /// <summary>Tank doluluk rengi: %60 ve üstü yeşil, %30 ve üstü turuncu, altı kırmızı.</summary>
    public static string TankColor(double ratio) => ratio >= 0.6 ? "#22c55e" : ratio >= 0.3 ? "#f97316" : "#ef4444";

    public static string RowStyle(MachineState s) => s switch
    {
        MachineState.Running => "bg-green-900/20 border-green-800",
        MachineState.Down => "bg-red-900/20 border-red-800",
        MachineState.Closed => "bg-blue-900/20 border-blue-800",
        _ => "bg-slate-800/50 border-slate-700"
    };

    public static string Dot(MachineState s) => s switch
    {
        MachineState.Running => "bg-green-400 animate-pulse",
        MachineState.Down => "bg-red-400 animate-pulse",
        MachineState.Closed => "bg-blue-400",
        _ => "bg-slate-500"
    };

    public static string StatusText(MachineState s) => s switch
    {
        MachineState.Running => "Çalışıyor",
        MachineState.Down => "⚠ Durdu",
        MachineState.Closed => "✓ Kapandı",
        _ => "Pasif"
    };

    public static string StatusColor(MachineState s) => s switch
    {
        MachineState.Running => "text-green-400",
        MachineState.Down => "text-red-400",
        MachineState.Closed => "text-blue-400",
        _ => "text-slate-500"
    };

    public static string BadgeClass(MachineState s) => s switch
    {
        MachineState.Running => "bg-green-900/50 text-green-400 border border-green-700",
        MachineState.Down => "bg-red-900/50 text-red-400 border border-red-700",
        MachineState.Closed => "bg-blue-900/50 text-blue-400 border border-blue-700",
        _ => "bg-slate-700 text-slate-400"
    };

    public static string BadgeText(MachineState s) => s switch
    {
        MachineState.Running => "● Çalışıyor",
        MachineState.Down => "● Duruyor",
        MachineState.Closed => "✓ Kapanış",
        _ => "● Pasif"
    };

    /// <summary>"%95" biçimi (eski uygulamada tam sayı yüzde).</summary>
    public static string Pct(double? ratio) => ratio is { } r ? "%" + Math.Round(r * 100).ToString("0", ProductionLabels.Tr) : "—";

    public static string Width(double? ratio) =>
        "width:" + ProductionLabels.Bar(ratio).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";

    /// <summary>"02 Aralık 2026" (eski uygulamanın tr-TR 2-digit gün biçimi).</summary>
    public static string Day(DateOnly d) => d.ToString("dd MMMM yyyy", ProductionLabels.Tr);

    public static string Kg(double v) => Math.Round(v).ToString("N0", ProductionLabels.Tr);
}
