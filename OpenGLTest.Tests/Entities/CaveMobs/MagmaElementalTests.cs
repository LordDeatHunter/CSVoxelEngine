using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Tests.Simulation.Caves;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental, the volcano dungeon's boss: it starts down in the lava, where it takes no damage, and rises by
/// itself; it surfaces now in the platform's center opening, now in open lava clear of the ring, the arms and the
/// stepping stones yet within a player's reach of one of them, melting
/// back down between, its feet always on the lava's surface; its blows catch only what is on their side and in their
/// reach; a player standing on the ring is struck when it is up at the center; and a client's mirror knows from the
/// attack count alone whether it is down.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MagmaElementalTests
{
    public MagmaElementalTests() => TestContent.EnsureLoaded();

    private const float Step = 0.05f;
    private static readonly float LavaTop = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1;

    private static MagmaElemental AtOpening(VolcanoSite site)
    {
        var (x, y, z) = VolcanoArena.OpeningCell(site);
        return new MagmaElemental(EntityRegistry.Require(MagmaElemental.EntityName),
            new Vector3(x + 0.5f, y + 1 + MobConfig.MagmaElementalSubmergedHeight * 0.5f, z + 0.5f), tier: 0);
    }

    /// <summary>Runs an elemental with nobody to fight until it has risen and its emerge has played out.</summary>
    internal static void Surface(MagmaElemental boss)
    {
        var chunks = new ChunkManager(null!);
        for (var frame = 0; frame < 400; frame++)
        {
            if (!boss.IsSubmerged && !boss.Animation.IsActionPlaying) return;
            boss.Update(Step, chunks, null);
        }
        Assert.Fail("the elemental never rose");
    }

    [Fact]
    public void AFreshBossIsDownTakesNoDamageAndRisesByItselfWithItsFeetOnTheLava() =>
        VolcanoBossTests.WithSite(site =>
        {
            var boss = AtOpening(site);
            Assert.True(boss.IsSubmerged);
            boss.TakeDamage(50);
            Assert.Equal(boss.MaxHealth, boss.Health);

            Surface(boss);
            Assert.False(boss.IsSubmerged);
            Assert.True(boss.BodyHeight > MobConfig.MagmaElementalSubmergedHeight);
            Assert.Equal(LavaTop, boss.Feet.Y, 3);
            boss.TakeDamage(50);
            Assert.True(boss.Health < boss.MaxHealth);
        });

    [Fact]
    public void ItSurfacesNowAtTheCenterNowInOpenLavaMeltingBetweenItsFeetAlwaysOnTheLava() =>
        VolcanoBossTests.WithSite(site =>
        {
            var boss = AtOpening(site);
            var chunks = new ChunkManager(null!);
            var spots = new List<Vector2>();
            var wasDown = true;
            for (var frame = 0; frame < (int)(900 / Step); frame++)
            {
                boss.Update(Step, chunks, null);
                Assert.Equal(LavaTop, boss.Feet.Y, 3);
                if (wasDown && !boss.IsSubmerged)
                    spots.Add(new Vector2(boss.Position.X - site.Deep.AxisX - 0.5f, boss.Position.Z - site.Deep.AxisZ - 0.5f));
                wasDown = boss.IsSubmerged;
            }

            Assert.True(spots.Count > 10, $"only {spots.Count} risings");
            var center = spots.Count(s => s.Length() < 0.5f);
            Assert.InRange(center, 1, spots.Count - 1);
            foreach (var spot in spots.Where(s => s.Length() >= 0.5f))
            {
                Assert.True(VolcanoArena.IsOpenLava(site, spot.X, spot.Y, MobConfig.MagmaElementalHalfExtent),
                    $"it rose at {spot}, not in open lava clear of the platform");
                // ...yet near enough some footing (an arm, the ring or a stepping stone) for a player there to strike it
                Assert.True(VolcanoArena.FootingDistance(site, spot.X, spot.Y) - MobConfig.MagmaElementalHalfExtent
                    <= MobConfig.MagmaElementalFootingReach + 1f, $"it rose at {spot}, out of every footing's reach");
            }
        });

    [Fact]
    public void ItsBlowsCatchOnlyWhatIsOnTheirSideAndInTheirReach() => VolcanoBossTests.WithSite(site =>
    {
        var boss = AtOpening(site);
        Surface(boss);
        // Facing -Z (yaw 0): its right is +X
        Vector3 Eye(float dx, float dz, float up = 0f) =>
            StubTarget.EyeAt(new Vector3(boss.Position.X + dx, LavaTop + up, boss.Position.Z + dz));

        Assert.True(boss.StrikeCatches(MagmaElemental.Strike.Slam, 1, Eye(1.5f, -3.5f)));
        Assert.False(boss.StrikeCatches(MagmaElemental.Strike.Slam, 1, Eye(-4f, -3.5f)));
        Assert.True(boss.StrikeCatches(MagmaElemental.Strike.Slam, -1, Eye(-1.5f, -3.5f)));
        Assert.True(boss.StrikeCatches(MagmaElemental.Strike.Sweep, 1, Eye(5f, 0f)));
        Assert.False(boss.StrikeCatches(MagmaElemental.Strike.Sweep, 1, Eye(-6f, 0f)));
        Assert.False(boss.StrikeCatches(MagmaElemental.Strike.Sweep, 1, Eye(MobConfig.MagmaElementalMeleeReach + 2, 0f)));
        Assert.True(boss.StrikeCatches(MagmaElemental.Strike.Smash, 1, Eye(0f, -3.5f)));
        Assert.False(boss.StrikeCatches(MagmaElemental.Strike.Smash, 1, Eye(0f, 5f)));
        // High over the lava nothing reaches
        Assert.False(boss.StrikeCatches(MagmaElemental.Strike.Smash, 1, Eye(0f, -3.5f, 12f)));
    });

    [Fact]
    public void APlayerStandingOnTheRingIsStruckWhenItIsUpAtTheCenter() => VolcanoBossTests.WithSite(site =>
    {
        var boss = AtOpening(site);
        Surface(boss);
        Assert.True(boss.AtCenter);
        var chunks = new ChunkManager(null!);
        var target = new StubTarget(StubTarget.EyeAt(new Vector3(boss.Position.X + 5f, LavaTop, boss.Position.Z)));
        var caught = 0;
        for (var frame = 0; frame < (int)(6 / Step) && !boss.IsSubmerged; frame++)
        {
            boss.Update(Step, chunks, target);
            if (boss.TryTakeStrike(out var blow, out var side) && boss.StrikeCatches(blow, side, target.Eye)) caught++;
        }
        Assert.True(caught > 0, "no blow reached the ring");
    });

    [Fact]
    public void AMirrorKnowsFromTheAttackCountAloneWhetherItIsDown() => VolcanoBossTests.WithSite(site =>
    {
        var server = AtOpening(site);
        var mirror = AtOpening(site);
        mirror.MirrorAttackCount(server.AttackCount);
        Surface(server);
        mirror.MirrorAttackCount(server.AttackCount);
        Assert.False(mirror.IsSubmerged);
        Assert.Equal(server.BodyHeight, mirror.BodyHeight);

        var chunks = new ChunkManager(null!);
        for (var frame = 0; frame < (int)(30 / Step) && !server.IsSubmerged; frame++)
            server.Update(Step, chunks, null);
        Assert.True(server.IsSubmerged);
        mirror.MirrorAttackCount(server.AttackCount);
        Assert.True(mirror.IsSubmerged);
    });
}
