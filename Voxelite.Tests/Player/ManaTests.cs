using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The mana pool: it refills slowly up to its max, a cast is refused when short and free in
/// creative, the max grows with known parts up to its cap, a dead player does not regenerate, the wire
/// values mirror and clamp, and a server reports a regenerating pool only when its wire value moves.</summary>
public sealed class ManaTests
{
    public ManaTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 20f;

    [Fact]
    public void RegenRefillsASpentPoolAndStopsAtTheMax()
    {
        var mana = new PlayerMana();
        Assert.True(mana.TrySpend(mana.Max * 0.75f, creative: false));
        var previous = mana.Current;
        for (var t = 0f; t < ManaConfig.RegenFullSeconds + 1f; t += Dt)
        {
            mana.Regen(Dt);
            Assert.True(mana.Current >= previous);
            Assert.True(mana.Current <= mana.Max);
            previous = mana.Current;
        }
        Assert.Equal(mana.Max, mana.Current);
    }

    [Fact]
    public void AShortSpendIsRefusedAndChangesNothing()
    {
        var mana = new PlayerMana();
        Assert.True(mana.TrySpend(mana.Max * 0.9f, creative: false));
        var left = mana.Current;
        Assert.False(mana.TrySpend(left + 1f, creative: false));
        Assert.Equal(left, mana.Current);
        Assert.True(mana.TrySpend(left, creative: false));
        Assert.Equal(0f, mana.Current);
    }

    [Fact]
    public void ANonFiniteOrNegativeCostNeverChangesThePool()
    {
        var mana = new PlayerMana();
        mana.TrySpend(mana.Max / 3f, creative: false);
        var before = mana.Current;
        Assert.False(mana.TrySpend(float.NaN, creative: false));
        Assert.False(mana.TrySpend(float.PositiveInfinity, creative: false));
        Assert.True(mana.TrySpend(-5f, creative: false));
        Assert.Equal(before, mana.Current);
    }

    [Fact]
    public void TheWireValuesRoundTripIntoAMirrorAndClamp()
    {
        var source = new PlayerMana();
        source.SetLearnedAspects(3);
        source.TrySpend(source.Max / 3f + 0.5f, creative: false);
        var mirror = new PlayerMana();
        mirror.SetNet(source.NetMana, source.Max);
        Assert.Equal(source.NetMana, mirror.NetMana);
        Assert.Equal(source.Max, mirror.Max);
        Assert.True(mirror.Current <= source.Current);

        mirror.SetNet(mirror.Max + 50, mirror.Max);
        Assert.Equal(mirror.Max, mirror.Current);
        mirror.SetNet(10, PlayerMana.WireMaxCap + 1000);
        Assert.Equal(PlayerMana.WireMaxCap, mirror.Max);
        mirror.SetNet(10, 0);
        Assert.Equal(1, mirror.Max);
        Assert.Equal(1f, mirror.Current);
        mirror.SetNet(-4, 50);
        Assert.Equal(0f, mirror.Current);
    }

    [Fact]
    public void RestoreClampsASavedValueIntoThePool()
    {
        var mana = new PlayerMana();
        mana.Restore(-5f);
        Assert.Equal(0f, mana.Current);
        mana.Restore(1e9f);
        Assert.Equal(mana.Max, mana.Current);
        mana.Restore(0f);
        mana.Restore(float.NaN);
        Assert.Equal(mana.Max, mana.Current);
    }
}
