using Mes.Domain.Authorization;
using Mes.Infrastructure.Authorization;

namespace Mes.Tests.Domain;

public class AccessScopeTests
{
    [Fact]
    public void NoGrants_SeesNothing()
    {
        var scope = UserAccessService.ToScope([]);

        Assert.True(scope.IsEmpty);
        Assert.False(scope.CanSeeMachine(1, 1));
    }

    [Fact]
    public void PlantWideGrant_SeesEverything()
    {
        var scope = UserAccessService.ToScope([new UserAccessGrant { MachineId = 5 }, new UserAccessGrant()]);

        Assert.True(scope.IsPlantWide);
        Assert.True(scope.CanSeeLine(99));
        Assert.True(scope.CanSeeMachine(42, 99));
    }

    [Fact]
    public void LineGrant_SeesAllMachinesAndLineTotals_OfThatLineOnly()
    {
        var scope = UserAccessService.ToScope([new UserAccessGrant { LineId = 1 }]);

        Assert.True(scope.CanSeeLine(1));
        Assert.True(scope.CanSeeMachine(10, 1));
        Assert.False(scope.CanSeeMachine(20, 2));
    }

    [Fact]
    public void MachineGrant_SeesOnlyThatMachine_NotTheLineTotals()
    {
        var scope = UserAccessService.ToScope([new UserAccessGrant { MachineId = 10 }]);

        Assert.True(scope.IsMachineOnly);
        Assert.True(scope.CanSeeMachine(10, 1));
        Assert.False(scope.CanSeeMachine(11, 1)); // aynı hattaki diğer makine
        Assert.False(scope.CanSeeLine(1));
    }
}
