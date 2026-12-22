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
public class ProductionPlanItem
{
    public int Id { get; set; }
    public int LineId { get; set; }
    public ProductionLine Line { get; set; } = null!;

    /// <summary>1-4 arası hafta.</summary>
    public int WeekNumber { get; set; }

    public string ProductName { get; set; } = string.Empty;
    public int CapacityPerShift { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
}
