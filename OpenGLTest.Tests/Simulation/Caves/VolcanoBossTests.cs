using System.Collections.Generic;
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
/// The volcano boss's summoning by its item: an ember heart lying in the arena's lava opening is taken and raises exactly
/// one Magma Elemental, down in the lava; one anywhere else (on an arm, outside any volcano), or another while the boss
/// lives, is left alone; after a kill another heart summons again. And the fight in the real chamber: the boss rises
/// only in the opening or in open lava clear of the platform, its feet on the lava.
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

    private static int Hearts(Arena arena) => arena.Drops.Drops.CountOf(Heart);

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
        // Two hearts in one pile: a summon takes one of them
        arena.Drops.SpawnAt(Heart, arena.Opening, count: 2);
        arena.Boss.Update();
        var boss = arena.Mobs.Mobs.OfType<MagmaElemental>().Single();
        arena.Boss.Update();
        Assert.Equal(1, Bosses(arena));
        Assert.Equal(1, Hearts(arena));

        Kill(arena, boss);
        arena.Boss.Update();
        Assert.Equal(1, Bosses(arena));
        Assert.Equal(0, Hearts(arena));
        Assert.NotSame(boss, arena.Mobs.Mobs.OfType<MagmaElemental>().Single(m => m.Health > 0));
    });

    [Fact]
    public void InItsChamberItRisesOnlyInTheOpeningOrInOpenLavaItsFeetOnTheLava() => WithSite(site =>
    {
        var arena = Build(site);
        arena.Drops.SpawnAt(Heart, arena.Opening);
        arena.Boss.Update();
        var boss = arena.Mobs.Mobs.OfType<MagmaElemental>().Single();
        var risings = new List<Vector2>();
        var wasDown = true;
        // Light blows, so the fight lasts through many dives
        Kill(arena, boss, blow: 2, eachTick: () =>
        {
            Assert.Equal(arena.Opening.Y + 0.6f, boss.Feet.Y, 2);
            if (wasDown && !boss.IsSubmerged)
                risings.Add(new Vector2(boss.Position.X - arena.Opening.X, boss.Position.Z - arena.Opening.Z));
            wasDown = boss.IsSubmerged;
        });

        Assert.Contains(risings, r => r.Length() < 0.5f);
        Assert.Contains(risings, r => r.Length() >= 0.5f);
        foreach (var rising in risings.Where(r => r.Length() >= 0.5f))
            Assert.True(VolcanoArena.IsOpenLava(site, rising.X, rising.Y, MagmaElementalConfig.HalfExtent),
                $"it rose at {rising}, not in open lava clear of the platform");
    });

    // A fighter on the ring wears it down, a blow every tick it is spent, until it is dead
    private static void Kill(Arena arena, MagmaElemental boss, int blow = 12, System.Action? eachTick = null)
    {
        const float step = 0.05f;
        var chunks = new ChunkManager(null!);
        IMobTarget[] fighters = [new StubTarget(StubTarget.EyeAt(arena.Opening + new Vector3(5f, 0.6f, 0f)))];
        for (var frame = 0; frame < (int)(900f / step) && !boss.IsDying && !boss.IsDead; frame++)
        {
            arena.Mobs.Update(step, chunks, arena.Drops, fighters);
            if (boss.Spent) boss.TakeDamage(boss.ScaleDamage(blow, boss.Position));
            eachTick?.Invoke();
        }
        Assert.True(boss.IsDying || boss.IsDead, $"it never died: phase {boss.Phase}, health {boss.Health}");
        for (var frame = 0; frame < (int)(20f / step) && arena.Mobs.Mobs.Contains(boss); frame++)
            arena.Mobs.Update(step, chunks, arena.Drops, fighters);
        Assert.DoesNotContain(boss, arena.Mobs.Mobs);
    }
}
