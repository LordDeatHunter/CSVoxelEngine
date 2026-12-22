using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Tests.Entities.CaveMobs;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>
/// The volcano boss's summoning by its item: an ember heart lying in the arena's lava opening is taken and raises exactly
/// one Magma Elemental, down in the lava; one anywhere else (on an arm, outside any volcano), or another while the boss
/// lives, is left alone; after a kill another heart summons again.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VolcanoBossTests
{
    public VolcanoBossTests() => TestContent.EnsureLoaded();

    private static ushort Heart => ContentRegistry.RequireItem("ember_heart").Id;

    private sealed record Arena(CaveMobManager Mobs, DropManager Drops, VolcanoBoss Boss, Vector3 Opening);

    // The seed-1337 volcano's arena, its opening's center at the lava's surface
    private static Arena Build(VolcanoSite site)
    {
        var (x, y, z) = VolcanoArena.OpeningCell(site);
        var mobs = new CaveMobManager(null, null, null,
            elementalType: EntityRegistry.Require(MagmaElemental.EntityName));
        var drops = new DropManager();
        return new Arena(mobs, drops, new VolcanoBoss(mobs, drops), new Vector3(x + 0.5f, y + 0.4f, z + 0.5f));
    }

    internal static void WithSite(System.Action<VolcanoSite> test)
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

    private static int Bosses(Arena arena) => arena.Mobs.Mobs.Count(m => m is MagmaElemental { Health: > 0 });

    private static int Hearts(Arena arena) => arena.Drops.Drops.Count(d => d.BlockId == Heart);

    [Fact]
    public void AHeartInTheOpeningIsTakenAndRaisesExactlyOneBossDownInTheLava() => WithSite(site =>
    {
        var arena = Build(site);
        arena.Drops.SpawnAt(Heart, arena.Opening);
        for (var frame = 0; frame < 5; frame++)
            arena.Boss.Update();
        Assert.Equal(1, Bosses(arena));
        Assert.Equal(0, Hearts(arena));
        var boss = arena.Mobs.Mobs.OfType<MagmaElemental>().Single();
        Assert.True(boss.IsBoss);
        Assert.True(boss.IsSubmerged);
        Assert.True(VolcanoArena.InOpening(site, MathUtils.FloorToInt(boss.Feet.X), MathUtils.FloorToInt(boss.Feet.Y),
            MathUtils.FloorToInt(boss.Feet.Z)));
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
        Assert.Equal(0, Bosses(arena));
        Assert.Equal(2, Hearts(arena));
    });

    [Fact]
    public void WhileTheBossLivesAnotherHeartIsLeftAndAfterTheKillItSummonsAgain() => WithSite(site =>
    {
        var arena = Build(site);
        arena.Drops.SpawnAt(Heart, arena.Opening);
        arena.Boss.Update();
        var boss = arena.Mobs.Mobs.OfType<MagmaElemental>().Single();

        arena.Drops.SpawnAt(Heart, arena.Opening);
        arena.Boss.Update();
        Assert.Equal(1, Bosses(arena));
        Assert.Equal(1, Hearts(arena));

        MagmaElementalTests.Surface(boss);
        boss.TakeDamage(boss.MaxHealth * 10);
        arena.Boss.Update();
        Assert.Equal(1, Bosses(arena));
        Assert.Equal(0, Hearts(arena));
    });
}
