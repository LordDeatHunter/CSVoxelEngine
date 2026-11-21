using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Lod;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>
/// The volcano arena's boss fight, its state kept in the arena's heart block: a vulnerable target on the arena wakes
/// exactly one tyrant while the heart burns (a creative flyer, or a target off the arena, wakes none), the tyrant calls
/// its knights in once at half health, and its kill cools the heart for good, after which the arena never wakes again.
/// </summary>
[Collection("Worldgen seed")]
public sealed class VolcanoBossTests
{
    public VolcanoBossTests() => TestContent.EnsureLoaded();

    private static ushort Burning => ContentRegistry.RequireBlock("magma_heart").Id;
    private static ushort Cooled => ContentRegistry.RequireBlock("cooled_heart").Id;

    private sealed record Arena(ChunkManager Chunks, CaveMobManager Mobs, VolcanoBoss Boss, (int X, int Y, int Z) Heart);

    // The seed-1337 volcano's arena: the chunk holding its heart, loaded with the heart burning
    private static Arena Build(VolcanoSite site)
    {
        var heart = VolcanoShaft.HeartCell(site);
        var chunks = new ChunkManager(null!);
        var position = new Vector3(heart.X >> Chunk.SizeShift, heart.Y >> Chunk.SizeShift, heart.Z >> Chunk.SizeShift);
        var chunk = new Chunk(null!, position, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[position] = chunk;
        chunk.SetBlockRaw(heart.X & Chunk.SizeMask, heart.Y & Chunk.SizeMask, heart.Z & Chunk.SizeMask, Burning, 0);
        var mobs = new CaveMobManager(null, null, null, cinderKnightType: EntityRegistry.Require(CinderKnight.EntityName),
            tyrantType: EntityRegistry.Require(MagmaTyrant.EntityName));
        var writer = new TowerBlockWriter(chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(),
            new LodManager(null!), (_, _, _) => { }, null);
        return new Arena(chunks, mobs, new VolcanoBoss(mobs, writer), heart);
    }

    private static StubTarget OnArena((int X, int Y, int Z) heart, float offset) =>
        new(StubTarget.EyeAt(new Vector3(heart.X + offset + 0.5f, heart.Y, heart.Z + 0.5f)));

    private static ushort HeartOf(Arena arena)
    {
        arena.Chunks.TryGetCell(arena.Heart.X, arena.Heart.Y, arena.Heart.Z, out var id, out _);
        return id;
    }

    private static void WithSite(System.Action<VolcanoSite> test)
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            var site = VolcanoSites.SiteAt(-8, -4);
            Assert.True(site.Exists && site.Deep.Exists);
            test(site);
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    private static int Tyrants(Arena arena) => arena.Mobs.Mobs.Count(m => m is MagmaTyrant { Health: > 0 });

    [Fact]
    public void AVulnerableTargetOnTheArenaWakesExactlyOneTyrant() => WithSite(site =>
    {
        var arena = Build(site);
        var target = OnArena(arena.Heart, 10f);
        for (var frame = 0; frame < 5; frame++)
            arena.Boss.Update(arena.Chunks, [target]);
        Assert.Equal(1, Tyrants(arena));
        Assert.True(arena.Mobs.Mobs.OfType<MagmaTyrant>().Single().IsBoss);
    });

    [Fact]
    public void AFlyerOrATargetOffTheArenaWakesNothing() => WithSite(site =>
    {
        var arena = Build(site);
        var flyer = OnArena(arena.Heart, 10f);
        flyer.IsFlying = true;
        var above = new StubTarget(StubTarget.EyeAt(new Vector3(arena.Heart.X + 10.5f, arena.Heart.Y + 40, arena.Heart.Z)));
        arena.Boss.Update(arena.Chunks, [flyer, above]);
        Assert.Equal(0, Tyrants(arena));
    });

    [Fact]
    public void TheKillCoolsTheHeartAndTheArenaNeverWakesAgain() => WithSite(site =>
    {
        var arena = Build(site);
        var target = OnArena(arena.Heart, 10f);
        arena.Boss.Update(arena.Chunks, [target]);
        var tyrant = arena.Mobs.Mobs.OfType<MagmaTyrant>().Single();

        tyrant.TakeDamage(tyrant.MaxHealth * 10);
        arena.Boss.Update(arena.Chunks, [target]);
        Assert.Equal(Cooled, HeartOf(arena));

        // Long after the body is gone the cooled heart wakes nothing
        var fresh = new VolcanoBoss(arena.Mobs, new TowerBlockWriter(arena.Chunks, new FluidManager(),
            new LeafDecayManager(), new FallingBlockManager(), new LodManager(null!), (_, _, _) => { }, null));
        fresh.Update(arena.Chunks, [target]);
        Assert.Equal(0, Tyrants(arena));
    });

    [Fact]
    public void TheTyrantCallsItsKnightsInOnceAtHalfHealth() => WithSite(site =>
    {
        var arena = Build(site);
        var target = OnArena(arena.Heart, 10f);
        arena.Boss.Update(arena.Chunks, [target]);
        var tyrant = arena.Mobs.Mobs.OfType<MagmaTyrant>().Single();
        int Knights() => arena.Mobs.Mobs.Count(m => m is CinderKnight);

        tyrant.TakeDamage(tyrant.MaxHealth / 4);
        arena.Boss.Update(arena.Chunks, [target]);
        Assert.Equal(0, Knights());

        tyrant.TakeDamage(tyrant.MaxHealth / 2);
        arena.Boss.Update(arena.Chunks, [target]);
        var called = Knights();
        Assert.True(called > 0);
        arena.Boss.Update(arena.Chunks, [target]);
        Assert.Equal(called, Knights());
    });
}
