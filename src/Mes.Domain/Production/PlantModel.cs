namespace Mes.Domain.Production;

/// <summary>Üretim hattı (ör. "A Hattı"). Hatlar ve makineler veritabanında; kodda isim yok.</summary>
public class ProductionLine
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Ekranda hattı ayırt eden renk (#RRGGBB).</summary>
    public string Color { get; set; } = "#14b8a6";

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public List<Machine> Machines { get; set; } = [];
}

public enum MachineType
{
    Filling,
    BlowMolding,
    Labeling,
    Packing,
    Palletizing,
    Depalletizing,
    Barcode
}

public class Machine
{
    public int Id { get; set; }
    public int LineId { get; set; }
    public ProductionLine Line { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public MachineType Type { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Product
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int LineId { get; set; }
    public ProductionLine Line { get; set; } = null!;

    /// <summary>Hattın bu üründe saatte üretebileceği ideal adet (kapasite).</summary>
    public int IdealRatePerHour { get; set; }

    /// <summary>Bir kolide kaç adet var (ör. 24'lü koli).</summary>
    public int PiecesPerCase { get; set; } = 24;

    /// <summary>Bir palette kaç koli var.</summary>
    public int CasesPerPallet { get; set; } = 100;

    public bool IsActive { get; set; } = true;
}

/// <summary>Vardiya. Bitiş başlangıçtan küçükse gece yarısını geçen vardiyadır (ör. 00:00-08:00 değil, 16:00-00:00).</summary>
public class Shift
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public int SortOrder { get; set; }

    public bool CrossesMidnight => End <= Start;

    public int DurationMinutes => (int)(CrossesMidnight
        ? TimeSpan.FromDays(1) - (Start - End)
        : End - Start).TotalMinutes;

    public bool Contains(TimeOnly time) => CrossesMidnight
        ? time >= Start || time < End
        : time >= Start && time < End;

    /// <summary>
    /// Verilen yerel zamanın ait olduğu "üretim günü". Gece yarısını geçen vardiyanın
    /// gece yarısından sonraki kısmı bir önceki güne sayılır (vardiya başladığı güne aittir).
    /// </summary>
    public DateOnly ProductionDateOf(DateTime local) =>
        CrossesMidnight && TimeOnly.FromDateTime(local) < End
            ? DateOnly.FromDateTime(local).AddDays(-1)
            : DateOnly.FromDateTime(local);
}

public enum DowntimeCategory
{
    Unplanned,
    Planned
}

public class DowntimeReason
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DowntimeCategory Category { get; set; }
    public bool IsActive { get; set; } = true;
}

public class MonthlyTarget
{
    public int Id { get; set; }
    public int LineId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public int TargetQuantity { get; set; }

    /// <summary>Aylık hedefin bir güne düşen payı (ayın gün sayısına bölünür).</summary>
    public double DailyTarget => TargetQuantity / (double)DateTime.DaysInMonth(Year, Month);
}
