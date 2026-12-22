namespace Mes.Domain.Production;

/// <summary>Kapanışta sayımın birimi: dolum adet, paketleme koli, paletleme palet sayar.</summary>
public enum CountUnit
{
    Piece,
    Case,
    Pallet
}

/// <summary>
/// Bir makinenin belirli bir üründe bir vardiyada (tam süre, duruşsuz) çıkarabileceği miktar.
/// Makine verimi bu değere göre hesaplanır. Değerler veritabanında; ekrandan değiştirilir.
/// </summary>
public class MachineCapacity
{
    public int Id { get; set; }
    public int MachineId { get; set; }
    public Machine Machine { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int CapacityPerShift { get; set; }
    public CountUnit Unit { get; set; } = CountUnit.Piece;
}

/// <summary>
/// Operatörün vardiya başında makineyi başlattığı kayıt ("Start"). Bir makine bir vardiyada bir kez başlatılır.
/// Hangi ürünün üretileceği burada seçilir; verim bu ürünün kapasitesine göre hesaplanır.
/// </summary>
public class MachineStart
{
    public long Id { get; set; }
    public int MachineId { get; set; }
    public Machine Machine { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int ShiftId { get; set; }
    public Shift Shift { get; set; } = null!;
    public DateOnly ProductionDate { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public string? Note { get; set; }

    /// <summary>İşlemi yapan personel (listeden seçilir). OperatorId giriş yapan hesap, OperatorName personelin o anki adıdır.</summary>
    public int? PersonnelId { get; set; }
    public Guid OperatorId { get; set; }
    public string OperatorName { get; set; } = string.Empty;
    public bool IsCancelled { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
}

public enum MachineState
{
    /// <summary>Bu vardiyada başlatılmamış.</summary>
    Idle,

    /// <summary>Başlatılmış ve çalışıyor.</summary>
    Running,

    /// <summary>Açık bir duruşu var.</summary>
    Down,

    /// <summary>Bu vardiyanın kapanışı girilmiş.</summary>
    Closed
}

/// <summary>
/// Makine verimi (0-1). Kural:
/// - Kapanış (net üretim) girilmişse: net / vardiya kapasitesi. Duruş ayrıca düşülmez; net zaten duruştan etkilenmiştir.
/// - Kapanış yoksa: duruşta kaybedilen süre kadar kapasite kaybı varsayılır: 1 - duruş / çalışılan süre.
/// </summary>
public static class MachineEfficiency
{
    /// <summary>Kapanış verimi: net / vardiya kapasitesi. Kapanış ekranındaki canlı yüzde de bunu kullanır.</summary>
    public static double? FromClosing(int? capacityPerShift, int netQuantity) =>
        capacityPerShift is > 0 ? Math.Clamp(netQuantity / (double)capacityPerShift.Value, 0, 1) : null;

    public static double? Calculate(int capacityPerShift, int shiftMinutes, double elapsedMinutes, double downtimeMinutes, int? netQuantity)
    {
        if (capacityPerShift <= 0 || shiftMinutes <= 0)
        {
            return null;
        }

        if (netQuantity is { } net)
        {
            return FromClosing(capacityPerShift, net);
        }

        var worked = Math.Clamp(elapsedMinutes, 0, shiftMinutes);
        if (worked <= 0)
        {
            return null;
        }

        return Math.Clamp(1 - downtimeMinutes / worked, 0, 1);
    }
}
