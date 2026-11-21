using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>
/// The volcano arena's boss fight, summoned by its item: an ember heart lying in the arena's lava opening is taken and
/// raises exactly one tyrant; one anywhere else (on an arm, outside any volcano), or another while the tyrant lives, is
/// left alone; after a kill another heart summons again; and the tyrant calls its knights in once at half health.
/// </summary>
[Collection("Worldgen seed")]
public sealed class VolcanoBossTests
{
    public VolcanoBossTests() => TestContent.EnsureLoaded();

    private static ushort Heart => ContentRegistry.RequireItem("ember_heart").Id;

    private sealed record Arena(CaveMobManager Mobs, DropManager Drops, VolcanoBoss Boss, Vector3 Opening, VolcanoSite Site);

    // The seed-1337 volcano's arena, its opening's center at the lava's surface
    private static Arena Build(VolcanoSite site)
    {
        var (x, y, z) = VolcanoArena.OpeningCell(site);
        var mobs = new CaveMobManager(null, null, null, cinderKnightType: EntityRegistry.Require(CinderKnight.EntityName),
            tyrantType: EntityRegistry.Require(MagmaTyrant.EntityName));
        var drops = new DropManager();
        return new Arena(mobs, drops, new VolcanoBoss(mobs, drops), new Vector3(x + 0.5f, y + 0.4f, z + 0.5f), site);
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

    private static int Hearts(Arena arena) => arena.Drops.Drops.Count(d => d.BlockId == Heart);

    [Fact]
    public void AHeartInTheOpeningIsTakenAndRaisesExactlyOneTyrant() => WithSite(site =>
    {
        var arena = Build(site);
        arena.Drops.SpawnAt(Heart, arena.Opening);
        for (var frame = 0; frame < 5; frame++)
            arena.Boss.Update();
        Assert.Equal(1, Tyrants(arena));
        Assert.Equal(0, Hearts(arena));
        Assert.True(arena.Mobs.Mobs.OfType<MagmaTyrant>().Single().IsBoss);
    });

    [Fact]
    public void AHeartOnAnArmOrFarFromAnyVolcanoIsLeftAlone() => WithSite(site =>
    {
        var arena = Build(site);
        var (chestX, chestY, chestZ) = VolcanoArena.ChestCellOf(site);
        arena.Drops.SpawnAt(Heart, new Vector3(chestX + 0.5f, chestY + 1.2f, chestZ + 0.5f));
        arena.Drops.SpawnAt(Heart, new Vector3(0.5f, 64f, 0.5f));
        // Another item in the opening summons nothing either
        arena.Drops.SpawnAt(ContentRegistry.RequireItem("volcanic_key").Id, arena.Opening);
        arena.Boss.Update();
        Assert.Equal(0, Tyrants(arena));
        Assert.Equal(2, Hearts(arena));
    });

    [Fact]
    public void WhileTheTyrantLivesAnotherHeartIsLeftAndAfterTheKillItSummonsAgain() => WithSite(site =>
    {
        var arena = Build(site);
        arena.Drops.SpawnAt(Heart, arena.Opening);
        arena.Boss.Update();
        var tyrant = arena.Mobs.Mobs.OfType<MagmaTyrant>().Single();

        arena.Drops.SpawnAt(Heart, arena.Opening);
        arena.Boss.Update();
        Assert.Equal(1, Tyrants(arena));
        Assert.Equal(1, Hearts(arena));

        tyrant.TakeDamage(tyrant.MaxHealth * 10);
        arena.Boss.Update();
        Assert.Equal(1, Tyrants(arena));
        Assert.Equal(0, Hearts(arena));
    });

    [Fact]
    public void TheTyrantCallsItsKnightsInOnceAtHalfHealth() => WithSite(site =>
    {
        var arena = Build(site);
        arena.Drops.SpawnAt(Heart, arena.Opening);
        arena.Boss.Update();
        var tyrant = arena.Mobs.Mobs.OfType<MagmaTyrant>().Single();
        int Knights() => arena.Mobs.Mobs.Count(m => m is CinderKnight);

        tyrant.TakeDamage(tyrant.MaxHealth / 4);
        arena.Boss.Update();
        Assert.Equal(0, Knights());

        tyrant.TakeDamage(tyrant.MaxHealth / 2);
        arena.Boss.Update();
        var called = Knights();
        Assert.True(called > 0);
        arena.Boss.Update();
        Assert.Equal(called, Knights());
    });
}
