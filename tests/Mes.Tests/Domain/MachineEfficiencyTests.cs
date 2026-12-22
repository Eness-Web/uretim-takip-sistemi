using Mes.Domain.Production;

namespace Mes.Tests.Domain;

public class MachineEfficiencyTests
{
    [Fact]
    public void WithClosing_UsesNetOverCapacity_WithoutDoublePenalty()
    {
        // 60 dk duruş olsa da kapanış girildiyse sadece net / kapasite (duruş zaten nete yansımış).
        var eff = MachineEfficiency.Calculate(capacityPerShift: 8000, shiftMinutes: 480, elapsedMinutes: 480, downtimeMinutes: 60, netQuantity: 6000);

        Assert.Equal(0.75, eff!.Value, 3);
    }

    [Fact]
    public void WithoutClosing_SubtractsDowntimeShareOfElapsedTime()
    {
        var eff = MachineEfficiency.Calculate(8000, 480, elapsedMinutes: 120, downtimeMinutes: 30, netQuantity: null);

        Assert.Equal(0.75, eff!.Value, 3);
    }

    [Fact]
    public void NoCapacity_ReturnsNull_AndResultIsClamped()
    {
        Assert.Null(MachineEfficiency.Calculate(0, 480, 100, 0, null));
        Assert.Equal(1.0, MachineEfficiency.Calculate(100, 480, 480, 0, 150)!.Value, 3);
    }

    [Fact]
    public void Tank_Update_ValidatesRange()
    {
        var tank = new Tank { CapacityKg = 100_000, CurrentKg = 10 };

        Assert.Throws<ArgumentOutOfRangeException>(() => tank.Update(100_000, 120_000, 14, DateTime.UtcNow, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => tank.Update(100_000, 50_000, -1, DateTime.UtcNow, "x"));

        tank.Update(100_000, 25_000, 14.5m, DateTime.UtcNow, "x");
        Assert.Equal(0.25, tank.FillRatio, 3);
    }
}
