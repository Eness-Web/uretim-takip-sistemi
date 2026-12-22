namespace Mes.Domain.Production;

public enum ReportPeriodType
{
    Weekly,
    Monthly
}

/// <summary>Rapor dönemi: haftalık (Pazartesi-Pazar) veya aylık. Bitiş günü dahildir.</summary>
public sealed record ReportPeriod(ReportPeriodType Type, DateOnly Start, DateOnly End)
{
    public static ReportPeriod WeekOf(DateOnly day)
    {
        var offset = ((int)day.DayOfWeek + 6) % 7; // Pazartesi = 0
        var start = day.AddDays(-offset);
        return new ReportPeriod(ReportPeriodType.Weekly, start, start.AddDays(6));
    }

    public static ReportPeriod MonthOf(DateOnly day)
    {
        var start = new DateOnly(day.Year, day.Month, 1);
        return new ReportPeriod(ReportPeriodType.Monthly, start, start.AddMonths(1).AddDays(-1));
    }

    public static ReportPeriod Of(ReportPeriodType type, DateOnly day) =>
        type == ReportPeriodType.Weekly ? WeekOf(day) : MonthOf(day);

    public int Days => End.DayNumber - Start.DayNumber + 1;

    public ReportPeriod Previous() => Of(Type, Start.AddDays(-1));

    public ReportPeriod Next() => Of(Type, End.AddDays(1));
}

/// <summary>
/// Rapor e-postasının gideceği adres (kurumsal veya kişisel). Bir sistem kullanıcısına bağlıdır:
/// rapora o kullanıcının rolü ve erişim alanı karar verir (ör. A Hattı mühendisi sadece A Hattı'nı alır).
/// </summary>
public class ReportRecipient
{
    public int Id { get; set; }

    /// <summary>Bağlı kullanıcı. Boşsa (eski kayıt) rapor gönderilmez.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Kaydedildiği andaki ad; ekranda ve e-postada kullanıcının güncel adı kullanılır.</summary>
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool ReceivesWeekly { get; set; } = true;
    public bool ReceivesMonthly { get; set; } = true;
    public bool IsActive { get; set; } = true;
}

/// <summary>Gönderilmiş rapor. (Tür, Dönem başı) benzersizdir: zamanlayıcı aynı raporu iki kez göndermez.</summary>
public class ReportDispatch
{
    public long Id { get; set; }
    public ReportPeriodType PeriodType { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateTime SentAtUtc { get; set; }
    public int RecipientCount { get; set; }
    public bool IsManual { get; set; }

    /// <summary>
    /// Otomatik gönderimde "Weekly:2026-12-14" gibi dolu ve benzersiz; elle gönderimde boş (null).
    /// MySQL'de benzersiz indeks birden çok NULL'a izin verdiği için elle gönderim sınırsız kalır.
    /// </summary>
    public string? AutoKey { get; set; }

    public static string KeyFor(ReportPeriod period) => $"{period.Type}:{period.Start:yyyy-MM-dd}";
}
