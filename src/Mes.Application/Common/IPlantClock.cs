namespace Mes.Application.Common;

/// <summary>
/// Fabrikanın yerel saati. Veritabanında zamanlar UTC tutulur; "bugün", "şu anki vardiya"
/// gibi sorular ise fabrikanın saat dilimine göre cevaplanır (sunucu nerede çalışırsa çalışsın).
/// </summary>
public interface IPlantClock
{
    DateTime UtcNow { get; }

    DateTime LocalNow { get; }

    DateOnly Today { get; }

    DateTime ToLocal(DateTime utc);

    DateTime ToUtc(DateTime local);
}

public sealed class PlantOptions
{
    public const string SectionName = "Plant";

    /// <summary>IANA saat dilimi kimliği. .NET 6+ Windows'ta da IANA kimliklerini tanır.</summary>
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
}
