namespace Mes.Domain.Production;

public enum GasType
{
    Nitrogen,
    CarbonDioxide
}

/// <summary>
/// Gaz tankı (dolumda kullanılan azot / CO₂). Seviye ve basınç sahadan okunup elle güncellenir.
/// Tank adları veritabanında; demo veride tedarikçi adı yoktur ("CO₂ Tankı 1" gibi).
/// </summary>
public class Tank
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public GasType Gas { get; set; }
    public int CapacityKg { get; set; }
    public int CurrentKg { get; set; }
    public decimal PressureBar { get; set; }
    public int SortOrder { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public string UpdatedByName { get; set; } = string.Empty;

    public double FillRatio => CapacityKg <= 0 ? 0 : Math.Clamp(CurrentKg / (double)CapacityKg, 0, 1);

    /// <summary>Seviyeyi günceller. Kural: miktar 0 ile kapasite arasında, basınç negatif olamaz.</summary>
    public void Update(int capacityKg, int currentKg, decimal pressureBar, DateTime nowUtc, string byName)
    {
        if (capacityKg <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacityKg), "Kapasite sıfırdan büyük olmalı.");
        }

        if (currentKg < 0 || currentKg > capacityKg)
        {
            throw new ArgumentOutOfRangeException(nameof(currentKg), "Miktar 0 ile kapasite arasında olmalı.");
        }

        if (pressureBar < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pressureBar), "Basınç negatif olamaz.");
        }

        CapacityKg = capacityKg;
        CurrentKg = currentKg;
        PressureBar = pressureBar;
        UpdatedAtUtc = nowUtc;
        UpdatedByName = byName;
    }
}

/// <summary>Aylık üretim planı satırı: hangi hatta, ayın kaçıncı haftasında, hangi ürün (vardiya kapasitesi ve tarih aralığı isteğe bağlı).</summary>
public enum PlanKind
{
    Weekly,
    Daily
}

/// <summary>
/// Üretim planı satırı: bir hattın bir haftada ya da bir günde üreteceği miktar.
/// Kural: hattın o aydaki satırlarının toplamı (haftalık + günlük) aylık hedefi aşamaz.
/// </summary>
public class ProductionPlanItem
{
    public int Id { get; set; }
    public int LineId { get; set; }
    public ProductionLine Line { get; set; } = null!;

    public PlanKind Kind { get; set; }

    /// <summary>Ayın 1-4 arası haftası (günlük satırda o günün haftası).</summary>
    public int WeekNumber { get; set; }

    /// <summary>Bu hafta/gün için planlanan üretim (adet).</summary>
    public int PlannedQuantity { get; set; }

    public string ProductName { get; set; } = string.Empty;
    public int CapacityPerShift { get; set; }

    /// <summary>Haftalıkta haftanın ilk/son günü; günlükte ikisi de o gün. Satırın ayı buradan bellidir.</summary>
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    /// <summary>Ay 4 haftaya bölünür: 1-7, 8-14, 15-21 ve 22-ay sonu.</summary>
    public static (DateOnly Start, DateOnly End) WeekRange(int year, int month, int week)
    {
        var start = new DateOnly(year, month, (week - 1) * 7 + 1);
        return (start, week == 4 ? new DateOnly(year, month, DateTime.DaysInMonth(year, month)) : start.AddDays(6));
    }

    public static int WeekOf(DateOnly day) => Math.Min((day.Day - 1) / 7 + 1, 4);
}
