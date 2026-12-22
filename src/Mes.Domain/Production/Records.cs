namespace Mes.Domain.Production;

/// <summary>
/// Vardiya kapanışı: operatörün bir makine için girdiği net üretim ve fire. Silinmez; yanlışsa iptal edilir (IsCancelled) ki iz kalsın.
/// Miktarlar makinenin sayım birimindedir (Unit). Hattın üretimi dolum makinesinin kapanışından gelir.
/// Operatör adı o anki haliyle saklanır: kullanıcı sonra pasife alınsa da kayıtta adı görünür.
/// </summary>
public class ProductionRecord
{
    public long Id { get; set; }
    public int LineId { get; set; }
    public ProductionLine Line { get; set; } = null!;
    public int MachineId { get; set; }
    public Machine Machine { get; set; } = null!;
    public CountUnit Unit { get; set; } = CountUnit.Piece;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int ShiftId { get; set; }
    public Shift Shift { get; set; } = null!;

    /// <summary>Fabrika saatine göre üretim günü (vardiya başladığı gün).</summary>
    public DateOnly ProductionDate { get; set; }

    /// <summary>
    /// Kapanış anındaki vardiya kapasitesi (seçilen ürün + makine). Kayıtla birlikte saklanır:
    /// kapasite sonradan değişirse geçmiş günlerin verimi değişmez.
    /// </summary>
    public int CapacityPerShift { get; set; }

    public int GoodQuantity { get; set; }
    public int ScrapQuantity { get; set; }

    /// <summary>İşlemi yapan personel (listeden seçilir). OperatorId giriş yapan hesap, OperatorName personelin o anki adıdır.</summary>
    public int? PersonnelId { get; set; }
    public Guid OperatorId { get; set; }
    public string OperatorName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }

    public bool IsCancelled { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
}

/// <summary>Makine duruşu. EndedAtUtc boşsa duruş hâlâ sürüyor.</summary>
public class DowntimeRecord
{
    public long Id { get; set; }
    public int MachineId { get; set; }
    public Machine Machine { get; set; } = null!;
    public int ReasonId { get; set; }
    public DowntimeReason Reason { get; set; } = null!;
    public int ShiftId { get; set; }
    public DateOnly ProductionDate { get; set; }

    public DateTime StartedAtUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }

    public string? Note { get; set; }

    /// <summary>Arızanın sebebi (duruş kapatılırken zorunlu).</summary>
    public string? Cause { get; set; }

    /// <summary>Duruşu bitiren personel (başlatandan farklı olabilir).</summary>
    public string? EndedByName { get; set; }

    /// <summary>Nasıl çözüldüğü (duruş kapatılırken zorunlu).</summary>
    public string? Resolution { get; set; }

    /// <summary>İşlemi yapan personel (listeden seçilir). OperatorId giriş yapan hesap, OperatorName personelin o anki adıdır.</summary>
    public int? PersonnelId { get; set; }
    public Guid OperatorId { get; set; }
    public string OperatorName { get; set; } = string.Empty;
    public bool IsCancelled { get; set; }
    public DateTime? CancelledAtUtc { get; set; }

    public bool IsOpen => EndedAtUtc is null;

    /// <summary>Süre (dakika). Açık duruşta "şu ana kadar" geçen süre.</summary>
    public double DurationMinutes(DateTime nowUtc) =>
        Math.Max(0, ((EndedAtUtc ?? nowUtc) - StartedAtUtc).TotalMinutes);

    /// <summary>
    /// Duruşun verilen zaman aralığına düşen kısmı (dakika). Vardiyayı aşan duruş her vardiyaya kendi payı kadar yazılır.
    /// </summary>
    public double MinutesWithin(DateTime fromUtc, DateTime toUtc, DateTime nowUtc)
    {
        var end = EndedAtUtc ?? nowUtc;
        var from = StartedAtUtc > fromUtc ? StartedAtUtc : fromUtc;
        var to = end < toUtc ? end : toUtc;
        return Math.Max(0, (to - from).TotalMinutes);
    }

    /// <summary>Duruşu bitirir. Kural: bitmiş duruş tekrar bitirilemez, bitiş başlangıçtan önce olamaz.</summary>
    public void End(DateTime endedAtUtc, string cause, string resolution, string? endedByName = null)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException("Bu duruş zaten bitirilmiş.");
        }

        if (endedAtUtc < StartedAtUtc)
        {
            throw new InvalidOperationException("Duruş bitişi başlangıçtan önce olamaz.");
        }

        // Kural: arıza sebebi ve çözümü yazılmadan duruş kapatılamaz.
        if (string.IsNullOrWhiteSpace(cause) || string.IsNullOrWhiteSpace(resolution))
        {
            throw new InvalidOperationException("Arıza sebebi ve çözümü yazılmadan duruş kapatılamaz.");
        }

        EndedAtUtc = endedAtUtc;
        Cause = cause.Trim();
        Resolution = resolution.Trim();
        EndedByName = endedByName;
    }
}
