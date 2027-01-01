using System.Numerics;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

public sealed class CombatTests
{
    public CombatTests() => TestContent.EnsureLoaded();

    [Fact]
    public void PunchConeAcceptsAheadWithinReachAndRejectsBehindAndBeyond()
    {
        var origin = Vector3.Zero;
        var forward = new Vector3(1f, 0f, 0f);

        Assert.True(Combat.InPunchCone(origin, forward, new Vector3(2f, 0f, 0f), out var distance));
        Assert.Equal(2f, distance, precision: 4);
        Assert.False(Combat.InPunchCone(origin, forward, new Vector3(-1f, 0f, 0f), out _));
        Assert.False(Combat.InPunchCone(origin, forward, forward * (Combat.PunchReach + 1f), out _));
        Assert.False(Combat.InPunchCone(origin, forward, origin, out _));
    }
}
