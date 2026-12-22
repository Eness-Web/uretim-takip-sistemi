namespace Mes.Domain.Production;

/// <summary>Bir hattın bir dönemdeki göstergeleri. Oranlar 0-1 arası; veri yoksa null.</summary>
public sealed record LineKpi(
    int GoodQuantity,
    int ScrapQuantity,
    double TargetQuantity,
    double DowntimeMinutes,
    double PlannedMinutes,
    double? TargetAttainment,
    double? Availability,
    double? Quality)
{
    public int TotalQuantity => GoodQuantity + ScrapQuantity;
}

/// <summary>
/// KPI formülleri tek yerde ve saf (veritabanına dokunmaz): kolayca test edilir.
/// - Hedefe ulaşma = sağlam üretim / hedef
/// - Kullanılabilirlik = (planlı süre - duruş) / planlı süre
/// - Kalite = sağlam / (sağlam + fire)
/// </summary>
public static class KpiCalculator
{
    public static LineKpi Calculate(int good, int scrap, double target, double downtimeMinutes, double plannedMinutes)
    {
        var downtime = Math.Min(Math.Max(0, downtimeMinutes), Math.Max(0, plannedMinutes)); // planlı süreyi aşamaz

        double? attainment = target > 0 ? good / target : null;
        double? availability = plannedMinutes > 0 ? (plannedMinutes - downtime) / plannedMinutes : null;
        double? quality = good + scrap > 0 ? good / (double)(good + scrap) : null;

        return new LineKpi(good, scrap, target, downtime, plannedMinutes, attainment, availability, quality);
    }
}
