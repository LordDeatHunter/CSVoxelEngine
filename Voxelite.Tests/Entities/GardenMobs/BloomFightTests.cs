using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>The Old Bloom's rules, fought headless (<see cref="GardenFightRig"/>).</summary>
public sealed class BloomFightTests
{
    private static (GardenFightRig Rig, OldBloom Bloom) Fight(int seed)
    {
        var rig = new GardenFightRig(OldBloom.EntityName, seed, [], GardenFightRig.FighterAt(8f, 0f));
        return (rig, (OldBloom)rig.Boss);
    }

    private static Vector3 SideOf(OldBloom bloom, int heart) => bloom.Feet + OldBloom.HeartSide(heart) * 5f;

    private static void UntilOpen(GardenFightRig rig, OldBloom bloom) =>
        Assert.True(rig.RunUntil(() => bloom.Open, 90f), "its petals never opened");

    private static int[] Hearts(OldBloom bloom) =>
        Enumerable.Range(0, GardenBossConfig.Hearts).Select(bloom.HeartHealth).ToArray();

    [Fact]
    public void ItsShareOfHealthIsTheHeartsAndItDiesWithTheLastOne()
    {
        var (rig, bloom) = Fight(4);
        for (var heart = 0; heart < GardenBossConfig.Hearts; heart++)
        {
            Assert.Equal(Hearts(bloom).Sum(), bloom.Health);
            Assert.False(bloom.IsDead);
            UntilOpen(rig, bloom);
            rig.Strike(bloom.MaxHealth, SideOf(bloom, heart));
        }
        Assert.True(bloom.IsDead);
        Assert.All(bloom.BossBarParts, share => Assert.Equal(0f, share));
    }
}
