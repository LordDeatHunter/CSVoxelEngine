using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Goblins;

/// <summary>
/// The goblin chieftain (plans/COMBAT.md CB-12): a goblin from its own entity file that is bigger, tougher and
/// harder-hitting than the goblins it leads, never flees, raises a guard against a player facing it in reach (a plain
/// goblin has none), and leads a roaming pack only while no chieftain lives and its roam cooldown is out.
/// </summary>
public sealed class GoblinChieftainTests
{
    public GoblinChieftainTests() => TestContent.EnsureLoaded();

    private static Goblin Plain() => new(EntityRegistry.Require("goblin"), Vector3.Zero, ammo: 0, spawnIn: false);

    private static Goblin Chieftain() =>
        new(EntityRegistry.Require(Goblin.ChieftainEntityName), Vector3.Zero, ammo: 0, spawnIn: false);

    [Fact]
    public void TheChieftainIsBiggerTougherAndHitsHarderThanAGoblin()
    {
        var goblin = Plain();
        var chieftain = Chieftain();
        Assert.True(chieftain.IsChieftain);
        Assert.False(goblin.IsChieftain);
        Assert.True(chieftain.MaxHealth > goblin.MaxHealth, "the chieftain's pool is no bigger");
        Assert.True(chieftain.BodyHeight > goblin.BodyHeight, "the chieftain is no taller");
        Assert.True(chieftain.DangerDamage(MobConfig.GoblinMeleeDamage) > goblin.DangerDamage(MobConfig.GoblinMeleeDamage),
            "the chieftain hits no harder");
        // A champion chieftain grows on top of its own bulk
        var champion = Chieftain();
        champion.MakeChampion(ChampionTrait.None);
        Assert.True(champion.BodyHeight > chieftain.BodyHeight);
    }

    [Fact]
    public void AGoblinFleesAtLowHealthButTheChieftainFightsOn()
    {
        var goblin = Plain();
        var chieftain = Chieftain();
        goblin.TakeDamage(goblin.MaxHealth - 1);
        chieftain.TakeDamage(chieftain.MaxHealth - 1);
        Assert.True(goblin.IsFleeing);
        Assert.False(chieftain.IsFleeing);
    }

    [Fact]
    public void TheChieftainRaisesItsGuardAgainstAPlayerFacingItInReach()
    {
        Assert.Null(Plain().Guard);

        var chunks = MobTestWorld.Surface();
        var goblins = new GoblinManager(EntityRegistry.Require("goblin"));
        var (x, z) = (0, 0);
        var ground = TreeGenerator.HeightAt(x, z);
        var chieftain = goblins.SpawnChieftain(goblins.ChieftainCenter(x, ground, z), spawnIn: false)!;
        Assert.NotNull(chieftain.Guard);
        // A player right in front of it, looking at it (a stub reports no facing, which always faces the mob)
        var player = new StubTarget(StubTarget.EyeAt(chieftain.Feet + new Vector3(0f, 0f, -2f)));
        var raised = false;
        for (var t = 0f; t < 20f && !raised; t += 1f / 60f)
        {
            chieftain.Update(1f / 60f, chunks, player);
            raised = chieftain.Guard!.State == MobGuardState.Up;
        }
        Assert.True(raised, "the chieftain never raised its guard");
    }

    [Fact]
    public void AChieftainLedRoamNeedsNoLivingChieftain()
    {
        var goblins = new GoblinManager(EntityRegistry.Require("goblin"));
        Assert.True(goblins.RollsChieftainRoam(0f));
        Assert.False(goblins.RollsChieftainRoam(MobConfig.GoblinChieftainRoamChance), "a roll at the chance led a pack");
        var chieftain = goblins.SpawnChieftain(Vector3.Zero, spawnIn: false)!;
        Assert.False(goblins.RollsChieftainRoam(0f), "a second chieftain roams while one lives");
        chieftain.BeginDying();
        Assert.True(goblins.RollsChieftainRoam(0f));
    }
}
