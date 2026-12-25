using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Particles.Telegraphs;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Particles.Telegraphs;

/// <summary>
/// Whose attacks are marked on the ground (<see cref="BossGroundMarks"/>): a boss's while it winds up, and never an ordinary
/// mob's, however large its attack; a yeti's slam only shows the ring its impact sends out (<see cref="YetiShockRing"/>).
/// </summary>
public sealed class BossGroundMarksTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3 Middle = new(8.5f, 1f, 8.5f);

    public BossGroundMarksTests() => TestContent.EnsureLoaded();

    private static List<GroundMark> MarksOf(params Mob[] mobs)
    {
        var marks = new List<GroundMark>();
        BossGroundMarks.Collect(mobs, marks);
        return marks;
    }

    [Fact]
    public void ABossWindingUpMarksTheGroundItWillStrike()
    {
        var king = new SkeletonKing(EntityRegistry.Require(SkeletonKing.EntityName),
            Middle + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f), SkeletonKingHome.Unbound(Middle), spawnIn: false);
        king.MirrorAttackCount(SkeletonKing.VolleyVariant);
        Assert.Empty(MarksOf(king));

        // The next count that names its slam, as a client is told of one
        var count = SkeletonKing.VolleyVariant + 1;
        while (king.AttackClipFor(count) != SkeletonKing.SlamClip) count++;
        king.MirrorAttackCount(count);
        Assert.NotEmpty(MarksOf(king));
    }

    [Theory]
    [InlineData(RaptorAttack.Swoop)]
    [InlineData(RaptorAttack.Gust)]
    [InlineData(RaptorAttack.Boulder)]
    public void AnOrdinaryMobsAttackIsNeverMarked(RaptorAttack attack)
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = new SkyMobManager(EntityRegistry.Require(Galeraptor.EntityName), null);
        var raptor = (Galeraptor)manager.Spawn(Galeraptor.EntityName, Middle + new Vector3(3f, 3f, 0f), spawnIn: false)!;
        Assert.False(raptor.IsBoss);
        var target = new StubTarget(StubTarget.EyeAt(Middle));
        var drops = new DropManager();
        Assert.True(raptor.Begin(attack, target, chunks));
        for (var t = 0f; t < 20f && raptor.IsEngaged; t += Dt)
        {
            manager.Update(Dt, chunks, drops, [target]);
            Assert.Empty(MarksOf(raptor));
        }
        Assert.False(raptor.IsEngaged, $"the {attack} never ended");
    }

    [Fact]
    public void AYetisSlamShowsItsRingOnlyOnceTheFistsAreDown()
    {
        var yeti = new Yeti(EntityRegistry.Require(Yeti.EntityName), new Vector3(8f, 2.5f, 8f), spawnIn: false);
        yeti.MirrorAttackCount(0);
        var count = 1;
        while (yeti.AttackClipFor(count) != Yeti.SlamClip) count++;
        yeti.MirrorAttackCount(count);

        var ring = new List<GroundMark>();
        var landed = false;
        for (var t = 0f; t < 4f && !landed; t += Dt)
        {
            YetiShockRing.Collect(yeti, ring);
            Assert.Empty(ring);
            Assert.Empty(MarksOf(yeti));
            yeti.AnimateMirror(Dt);
            landed = yeti.TryTakeSlamLanded(out _);
        }
        Assert.True(landed, "the slam never landed");
        YetiShockRing.Collect(yeti, ring);
        Assert.Single(ring);
        Assert.Empty(MarksOf(yeti));
    }
}
