using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>
/// The Old Bloom's rules, fought headless (<see cref="GardenFightRig"/>): nothing hurts it while its petals are closed; open,
/// a blow lands on the one living heart that looks its way and never spills into another; a heart's death covers the rest
/// and starts the next phase; and the less health it has left, the more boulders its quake brings down.
/// </summary>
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
    public void NothingHurtsItFromAnySideUntilItsPetalsAreOpen()
    {
        var (rig, bloom) = Fight(1);
        var tried = 0;
        rig.RunUntil(() => bloom.Open, 90f, () =>
        {
            if (bloom.Open || bloom.Dormant) return;
            for (var heart = 0; heart < GardenBossConfig.Hearts; heart++)
                Assert.Equal(0, rig.Strike(500, SideOf(bloom, heart)));
            // Harm with no direction (a poison's tick) finds no way in either
            bloom.TakeDamage(500);
            Assert.Equal(bloom.MaxHealth, bloom.Health);
            tried++;
        });
        Assert.True(bloom.Open);
        Assert.True(tried > 0);

        // Open, every heart can be reached from its own side
        for (var heart = 0; heart < GardenBossConfig.Hearts; heart++)
        {
            var before = Hearts(bloom);
            Assert.True(rig.Strike(20, SideOf(bloom, heart)) > 0);
            var after = Hearts(bloom);
            for (var other = 0; other < GardenBossConfig.Hearts; other++)
                Assert.Equal(other == heart, after[other] < before[other]);
        }
    }

    [Fact]
    public void AMissileStopsAtTheClosedPetalsAndOnlyAtALivingHeartOnceTheyAreOpen()
    {
        var (rig, bloom) = Fight(2);
        var overHeart = bloom.Feet + new Vector3(0f, bloom.BodyHeight * 0.9f, 0f);
        Assert.True(bloom.OverlapsBox(overHeart, 0.1f));

        UntilOpen(rig, bloom);
        Assert.False(bloom.OverlapsBox(overHeart, 0.1f));
        for (var heart = 0; heart < GardenBossConfig.Hearts; heart++)
            Assert.True(bloom.OverlapsBox(bloom.HeartPoint(heart), 0.1f));

        rig.Strike(bloom.MaxHealth, SideOf(bloom, 1));
        UntilOpen(rig, bloom);
        Assert.False(bloom.OverlapsBox(bloom.HeartPoint(1), 0.1f));
        Assert.True(bloom.OverlapsBox(bloom.HeartPoint(0), 0.1f));
    }

    [Fact]
    public void ABlowNeverSpillsPastItsHeartWhoseDeathCoversTheOthersAndStartsTheNextPhase()
    {
        var (rig, bloom) = Fight(3);
        UntilOpen(rig, bloom);
        var phase = bloom.Phase;
        var full = Hearts(bloom);

        Assert.Equal(full[0], rig.Strike(bloom.MaxHealth, SideOf(bloom, 0)));
        Assert.Equal(new[] { 0, full[1], full[2] }, Hearts(bloom));
        Assert.False(bloom.IsDead);
        Assert.False(bloom.Open);
        Assert.Equal(phase + 1, bloom.Phase);
        Assert.Equal(0, rig.Strike(500, SideOf(bloom, 1)));

        // A dead heart's side stays shut, open or not
        UntilOpen(rig, bloom);
        Assert.Equal(0, rig.Strike(500, SideOf(bloom, 0)));
        Assert.True(rig.Strike(20, SideOf(bloom, 1)) > 0);
    }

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

    [Fact]
    public void TheLessHealthIsLeftTheMoreBouldersFall()
    {
        for (var share = 0.1f; share <= 1f; share += 0.1f)
            Assert.True(BloomFight.BouldersAt(share - 0.1f) >= BloomFight.BouldersAt(share));
        Assert.InRange(BloomFight.BouldersAt(0f), BloomFight.BouldersAt(1f) + 1, GardenBossConfig.BoulderMax);

        var (rig, bloom) = Fight(5);
        var whole = BouldersOfTheNextQuake(rig);
        UntilOpen(rig, bloom);
        rig.Strike(bloom.MaxHealth, SideOf(bloom, 0));
        Assert.True(BouldersOfTheNextQuake(rig) > whole);
    }

    private static int BouldersOfTheNextQuake(GardenFightRig rig)
    {
        int Falling() => rig.Boss.Marks.Count(mark => mark.Kind == GardenMarkKind.Boulder);
        Assert.True(rig.RunUntil(() => Falling() > 0, 90f), "it never shook the hall");
        return Falling();
    }

    [Fact]
    public void AThornSeedLeavesThornsWhereItWasMarkedToLandAndTheyWither()
    {
        var (rig, bloom) = Fight(6);
        UntilOpen(rig, bloom);
        // Seeds are what it learns when its first heart dies
        rig.Strike(bloom.MaxHealth, SideOf(bloom, 0));
        Assert.True(rig.RunUntil(() => bloom.Marks.Any(mark => mark.Kind == GardenMarkKind.ThornSeed), 90f));
        var seeds = bloom.Marks.Where(mark => mark.Kind == GardenMarkKind.ThornSeed).Select(mark => mark.Origin).ToArray();
        Assert.True(rig.RunUntil(() => bloom.Marks.Any(mark => mark.Kind == GardenMarkKind.ThornPatch), 10f));
        Assert.All(bloom.Marks.Where(mark => mark.Kind == GardenMarkKind.ThornPatch), patch => Assert.Contains(patch.Origin, seeds));
        var first = bloom.Marks.First(mark => mark.Kind == GardenMarkKind.ThornPatch).Id;
        Assert.True(rig.RunUntil(() => bloom.Marks.All(mark => mark.Id != first), GardenBossConfig.ThornPatchSeconds + 1f));
    }
}
