using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>The charged heavy blow and the quicker dagger.</summary>
public sealed class HeavyAttackTests
{
    public HeavyAttackTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ABlowIsOnlyAsChargedAsTheServersOwnClockAllows()
    {
        var swords = ItemRegistry.All.Where(i => i.Heavy != null).Take(2).ToArray();
        var (sword, other) = (swords[0], swords[1]);
        var rise = PlayerModel.SwordImpactProgress(SwordSwing.Heavy) * PlayerModel.SwordDuration(SwordSwing.Heavy);
        var strike = rise - PlayerModel.SwordChargeHoldProgress * PlayerModel.SwordDuration(SwordSwing.Heavy);
        var charge = sword.Heavy!.ChargeSeconds;
        var blade = new BladeCharge();

        // A blade never seen going up, whatever the client says of it
        Assert.Equal(0f, blade.ShareAt(sword, 1f, 100.0, 0.0));

        // An honest blow lands a strike after its release: its own share stands, full or not, and less is never raised
        blade.Raise(sword, 100.0);
        Assert.Equal(1f, blade.ShareAt(sword, 1f, 100.01 + charge + strike, 0.0));
        Assert.Equal(0.5f, blade.ShareAt(sword, 0.5f, 100.01 + charge * 0.5f + strike, 0.0));
        Assert.Equal(0.2f, blade.ShareAt(sword, 0.2f, 200.0, 0.0));

        // A claim there was no time for is cut down, further the less time there was
        var half = blade.ShareAt(sword, 1f, 100.0 + charge * 0.5f + strike, 0.0);
        Assert.InRange(half, 0.01f, 0.99f);
        Assert.True(blade.ShareAt(sword, 1f, 100.0 + charge * 0.25f + strike, 0.0) < half);

        // Another blade, or a lowered one, has charged nothing
        Assert.Equal(0f, blade.ShareAt(other, 1f, 200.0, 0.0));
        blade.Lower();
        Assert.Equal(0f, blade.ShareAt(sword, 1f, 200.0, 0.0));
    }
}
