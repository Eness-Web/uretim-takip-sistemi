namespace Mes.Domain.Production;

/// <summary>Vardiya planı üzerinde hesaplar: "şu an hangi vardiya?", "bugün şimdiye kadar kaç dakika planlıydı?".</summary>
public static class ShiftSchedule
{
    /// <summary>Verilen yerel zamanı kapsayan vardiya ve ait olduğu üretim günü. Hiçbiri kapsamıyorsa null.</summary>
    public static (Shift Shift, DateOnly ProductionDate)? Current(IEnumerable<Shift> shifts, DateTime local)
    {
        var time = TimeOnly.FromDateTime(local);
        var shift = shifts.FirstOrDefault(s => s.Contains(time));
        return shift is null ? null : (shift, shift.ProductionDateOf(local));
    }

    /// <summary>Biten vardiyanın kapanışı, bitişinden sonra bu süre boyunca hâlâ girilebilir.</summary>
    public static readonly TimeSpan LateClosing = TimeSpan.FromHours(1);

    /// <summary>Son <see cref="LateClosing"/> içinde bitmiş vardiya (geç kapanış için). Yoksa null.</summary>
    public static (Shift Shift, DateOnly ProductionDate)? JustEnded(IReadOnlyCollection<Shift> shifts, DateTime local)
    {
        var before = Current(shifts, local - LateClosing);
        var now = Current(shifts, local);
        return before is { } b && (now is null || now.Value.Shift.Id != b.Shift.Id) ? b : null;
    }

    /// <summary>Vardiyanın o üretim günündeki yerel başlangıç zamanı.</summary>
    public static DateTime StartOf(Shift shift, DateOnly productionDate) => productionDate.ToDateTime(shift.Start);

    /// <summary>
    /// Bir üretim gününde, verilen ana kadar geçen planlı süre (dakika).
    /// Geçmiş günler için tüm vardiyaların toplamı; bugün için sadece geçen kısım.
    /// </summary>
    public static double PlannedMinutesUntil(IEnumerable<Shift> shifts, DateOnly productionDate, DateTime localNow)
    {
        double total = 0;
        foreach (var shift in shifts)
        {
            var start = StartOf(shift, productionDate);
            var elapsed = (localNow - start).TotalMinutes;
            total += Math.Clamp(elapsed, 0, shift.DurationMinutes);
        }

        return total;
    }

    /// <summary>Bir üretim gününün toplam planlı süresi.</summary>
    public static double FullDayMinutes(IEnumerable<Shift> shifts) => shifts.Sum(s => s.DurationMinutes);
}
