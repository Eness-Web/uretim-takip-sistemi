using System.Globalization;
using Mes.Domain.Production;

namespace Mes.Web.Display;

/// <summary>Üretim ekranlarında sayı, yüzde ve enum'ların Türkçe gösterimi (tek yerde).</summary>
public static class ProductionLabels
{
    public static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static string Category(DowntimeCategory category) =>
        category == DowntimeCategory.Planned ? "Planlı" : "Plansız";

    public static string N(double value) => Math.Round(value).ToString("N0", Tr);

    public static string Pct(double? ratio) => ratio is { } r ? "%" + Math.Round(r * 100).ToString("0", Tr) : "—";

    /// <summary>Halka/çubuk için 0-100 arası (100'ü aşan değer görselde 100'de durur).</summary>
    public static double Bar(double? ratio) => ratio is { } r ? Math.Clamp(r * 100, 0, 100) : 0;

    public static string Minutes(double minutes) => minutes < 60
        ? $"{Math.Round(minutes):0} dk"
        : $"{Math.Floor(minutes / 60):0} sa {Math.Round(minutes % 60):0} dk";

    /// <summary>Hedefe ulaşma oranına göre renk sınıfı.</summary>
    public static string Level(double? ratio) => ratio switch
    {
        null => "lvl-none",
        >= 0.95 => "lvl-good",
        >= 0.8 => "lvl-warn",
        _ => "lvl-bad"
    };

    public static string Date(DateOnly date) => date.ToString("d MMMM yyyy, dddd", Tr);

    public static string ShortDate(DateOnly date) => date.ToString("d MMMM yyyy", Tr);

    /// <summary>Makine/hat verimi rengi (eski sistemle aynı eşikler: %90 ve %75).</summary>
    public static string EffLevel(double? ratio) => ratio switch
    {
        null => "lvl-none",
        >= 0.9 => "lvl-good",
        >= 0.75 => "lvl-warn",
        _ => "lvl-bad"
    };

    /// <summary>Tank doluluğu rengi (%60 üstü iyi, %30 altı kritik).</summary>
    public static string FillLevel(double ratio) => ratio >= 0.6 ? "lvl-good" : ratio >= 0.3 ? "lvl-warn" : "lvl-bad";

    public static string State(MachineState state) => state switch
    {
        MachineState.Running => "Çalışıyor",
        MachineState.Down => "Durdu",
        MachineState.Closed => "Kapandı",
        _ => "Pasif"
    };

    public static string StateClass(MachineState state) => state switch
    {
        MachineState.Running => "st-run",
        MachineState.Down => "st-down",
        MachineState.Closed => "st-closed",
        _ => "st-idle"
    };

    public static string Unit(CountUnit unit) => unit switch
    {
        CountUnit.Case => "koli",
        CountUnit.Pallet => "palet",
        _ => "adet"
    };

    public static string Gas(GasType gas) => gas == GasType.Nitrogen ? "N₂" : "CO₂";
}
