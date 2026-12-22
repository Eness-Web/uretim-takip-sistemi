using Mes.Domain.Production;

namespace Mes.Tests.Domain;

public class ProductionDomainTests
{
    private static readonly Shift Morning = new() { Id = 1, Name = "Sabah", Start = new(8, 0), End = new(16, 0) };
    private static readonly Shift Evening = new() { Id = 2, Name = "Akşam", Start = new(16, 0), End = new(0, 0) };
    private static readonly Shift Night = new() { Id = 3, Name = "Gece", Start = new(0, 0), End = new(8, 0) };
    private static readonly Shift[] All = [Morning, Evening, Night];

    [Fact]
    public void Kpi_CalculatesRatios()
    {
        var kpi = KpiCalculator.Calculate(good: 900, scrap: 100, target: 1200, downtimeMinutes: 48, plannedMinutes: 480);

        Assert.Equal(0.75, kpi.TargetAttainment!.Value, 3);
        Assert.Equal(0.9, kpi.Availability!.Value, 3);
        Assert.Equal(0.9, kpi.Quality!.Value, 3);
    }

    [Fact]
    public void Kpi_NoData_ReturnsNulls_AndDowntimeIsCappedByPlannedTime()
    {
        var empty = KpiCalculator.Calculate(0, 0, 0, 0, 0);
        Assert.Null(empty.TargetAttainment);
        Assert.Null(empty.Availability);
        Assert.Null(empty.Quality);

        var capped = KpiCalculator.Calculate(0, 0, 0, downtimeMinutes: 600, plannedMinutes: 480);
        Assert.Equal(0, capped.Availability);
    }

    [Theory]
    [InlineData(23, 30, 2)]
    [InlineData(0, 10, 3)]
    [InlineData(8, 0, 1)]
    [InlineData(15, 59, 1)]
    public void ShiftSchedule_FindsCurrentShift(int hour, int minute, int expectedShiftId)
    {
        var current = ShiftSchedule.Current(All, new DateTime(2026, 12, 21, hour, minute, 0));

        Assert.Equal(expectedShiftId, current!.Value.Shift.Id);
        Assert.Equal(new DateOnly(2026, 12, 21), current.Value.ProductionDate);
    }

    [Fact]
    public void Shift_OvernightShift_BelongsToStartDay()
    {
        var overnight = new Shift { Start = new(22, 0), End = new(6, 0) };

        Assert.True(overnight.CrossesMidnight);
        Assert.Equal(480, overnight.DurationMinutes);
        Assert.Equal(new DateOnly(2026, 12, 20), overnight.ProductionDateOf(new DateTime(2026, 12, 21, 3, 0, 0)));
    }

    [Fact]
    public void PlannedMinutes_CountsOnlyElapsedPartOfToday()
    {
        var day = new DateOnly(2026, 12, 21);

        Assert.Equal(600, ShiftSchedule.PlannedMinutesUntil(All, day, day.ToDateTime(new TimeOnly(10, 0)))); // gece 480 + sabah 120
        Assert.Equal(1440, ShiftSchedule.PlannedMinutesUntil(All, day, day.AddDays(2).ToDateTime(TimeOnly.MinValue)));
        Assert.Equal(0, ShiftSchedule.PlannedMinutesUntil(All, day.AddDays(1), day.ToDateTime(new TimeOnly(10, 0))));
    }

    [Fact]
    public void ReportPeriod_WeekStartsMonday_MonthCoversWholeMonth()
    {
        var week = ReportPeriod.WeekOf(new DateOnly(2026, 12, 21)); // Pazartesi
        Assert.Equal(new DateOnly(2026, 12, 21), week.Start);
        Assert.Equal(new DateOnly(2026, 12, 27), week.End);
        Assert.Equal(new DateOnly(2026, 12, 14), week.Previous().Start);

        var month = ReportPeriod.MonthOf(new DateOnly(2026, 2, 15));
        Assert.Equal(new DateOnly(2026, 2, 28), month.End);
        Assert.Equal(28, month.Days);
    }

    [Fact]
    public void Downtime_End_ValidatesState()
    {
        var start = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
        var downtime = new DowntimeRecord { StartedAtUtc = start };

        Assert.Throws<InvalidOperationException>(() => downtime.End(start.AddMinutes(-1), "Sebep", "Çözüm"));
        Assert.Throws<InvalidOperationException>(() => downtime.End(start.AddMinutes(25), "  ", "Çözüm")); // sebep zorunlu
        Assert.Throws<InvalidOperationException>(() => downtime.End(start.AddMinutes(25), "Sebep", ""));   // çözüm zorunlu
        downtime.End(start.AddMinutes(25), " Kayış gevşemiş ", "  Kayış değişti  ");

        Assert.Equal(25, downtime.DurationMinutes(start.AddHours(5)));
        Assert.Equal("Kayış değişti", downtime.Resolution);
        Assert.Equal("Kayış gevşemiş", downtime.Cause);
        Assert.Throws<InvalidOperationException>(() => downtime.End(start.AddMinutes(30), "Sebep", "Çözüm"));
    }

    [Fact]
    public void MonthlyTarget_DailyShare()
    {
        var target = new MonthlyTarget { Year = 2026, Month = 2, TargetQuantity = 28_000 };
        Assert.Equal(1000, target.DailyTarget);
    }
}
