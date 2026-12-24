using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using System.Linq;
using VoxelEngine.Entities.Wildlife;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>
/// The two global mob caps (<see cref="MobCaps"/>): the ring spawners of every kind stop at the
/// shared natural cap, a forced spawn passes it, nothing of any kind passes the hard cap, and a
/// mob playing its death counts toward neither; a natural spawn is also refused at a spot that is
/// already crowded (<see cref="MobCaps.AllowsNaturalSpawnAt"/>).
/// </summary>
public sealed class MobCapTests
{
    public MobCapTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 SlimeBody = new(0.5f, 1f + Slime.HalfExtent, 0.5f);
    private static readonly Vector3 GoblinBody = new(0.5f, 1f + Goblin.Height * 0.5f, 0.5f);

    private static (MobCaps caps, SlimeManager slimes, GoblinManager goblins) SharedManagers()
    {
        var caps = new MobCaps();
        return (caps, new SlimeManager(EntityRegistry.Require("slime"), caps),
            new GoblinManager(EntityRegistry.Require("goblin"), caps));
    }

    private static Camera HighCamera()
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(0.5f, 100f, 0.5f), yaw: 0f, pitch: 0f);
        return camera;
    }

    // Runs the slimes' ring spawner through enough intervals that it would surely have placed one
    // on the surface world had the cap allowed it.
    private static void RunSlimeRing(SlimeManager slimes, ChunkManager surface, Camera camera, int intervals = 40)
    {
        var drops = new DropManager();
        for (var i = 0; i < intervals && slimes.Slimes.Count == 0; i++)
            slimes.Update(MobConfig.SlimeSpawnIntervalSeconds + 0.01f, surface, drops, camera, night: 1f);
    }

    [Fact]
    public void ThePlainManagersCountEachOtherAgainstTheNaturalCap()
    {
        var (caps, slimes, goblins) = SharedManagers();
        // Goblins alone fill the natural cap, so the slimes' ring finds no room either
        for (var i = 0; i < MobConfig.MobNaturalCap; i++)
            Assert.NotNull(goblins.Spawn(GoblinBody, ammo: 0));

        Assert.False(caps.AllowsNaturalSpawn);
        RunSlimeRing(slimes, MobTestWorld.Surface(), HighCamera());
        Assert.Empty(slimes.Slimes);
    }

    [Fact]
    public void WithNaturalSpawnsOffTheRingPlacesNothingButAForcedSpawnStillLands()
    {
        var (caps, slimes, goblins) = SharedManagers();
        caps.NaturalSpawns = false;

        Assert.False(caps.AllowsNaturalSpawn);
        Assert.False(caps.AllowsWildlifeSpawn);
        Assert.False(caps.AllowsCritterSpawn);
        RunSlimeRing(slimes, MobTestWorld.Surface(), HighCamera());
        Assert.Empty(slimes.Slimes);
        Assert.NotNull(goblins.Spawn(GoblinBody, ammo: 0));

        // Back on, the same empty world spawns again
        caps.NaturalSpawns = true;
        RunSlimeRing(slimes, MobTestWorld.Surface(), HighCamera());
        Assert.NotEmpty(slimes.Slimes);
    }

    [Fact]
    public void ACrowdedSpotRefusesANaturalSpawnOfAnyKindWhileTheNaturalCapStillHasRoom()
    {
        var (caps, slimes, goblins) = SharedManagers();
        var spot = GoblinBody;
        var beyond = spot + new Vector3(MobConfig.MobLocalCapRadiusBlocks + 1f, 0f, 0f);

        // Both kinds count together toward the local crowd
        for (var i = 0; i < MobConfig.MobLocalCap; i++)
        {
            Assert.True(caps.AllowsNaturalSpawnAt(spot), $"refused with only {i} mobs at the spot");
            if (i % 2 == 0) Assert.NotNull(goblins.Spawn(spot, ammo: 0));
            else Assert.NotNull(slimes.Spawn(SlimeBody));
        }

        Assert.True(caps.AllowsNaturalSpawn);
        Assert.False(caps.AllowsNaturalSpawnAt(spot));
        Assert.True(caps.AllowsNaturalSpawnAt(beyond));

        // A dying mob no longer crowds the spot
        goblins.Goblins[0].BeginDying();
        Assert.True(caps.AllowsNaturalSpawnAt(spot));
    }

    [Theory]
    [InlineData(WildlifeKind.CaveRat)]
    [InlineData(WildlifeKind.PlagueRat)]
    [InlineData(WildlifeKind.GiantScarab)]
    public void AHostileKindOfTheWildFillsTheHostileCapsAndLeavesTheAnimalsTheirBudget(WildlifeKind kind)
    {
        var caps = new MobCaps();
        var wildlife = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), caps);
        var spot = new Vector3(0.5f, 100f, 0.5f);

        // A deer crowds nobody, the hostile kind does, up to the local cap
        for (var i = 0; i < MobConfig.MobLocalCap; i++)
            Assert.NotNull(wildlife.Spawn(Deer.EntityName, spot, spawnIn: false));
        Assert.True(caps.AllowsNaturalSpawnAt(spot));
        var animalsHaste = caps.WildlifeSpawnHaste;
        for (var i = 0; i < MobConfig.MobLocalCap; i++)
            Assert.NotNull(wildlife.Spawn(WildlifeSpecies.NameOf(kind), spot, spawnIn: false));
        Assert.False(caps.AllowsNaturalSpawnAt(spot));

        // Enough of them close the hostile cap and never touch the animals' own
        for (var i = MobConfig.MobLocalCap; i < caps.NaturalCap; i++)
            Assert.NotNull(wildlife.Spawn(WildlifeSpecies.NameOf(kind), spot, spawnIn: false));
        Assert.False(caps.AllowsNaturalSpawn);
        Assert.Equal(animalsHaste, caps.WildlifeSpawnHaste);
    }

    [Fact]
    public void ADyingMobFreesItsPlaceUnderTheNaturalCap()
    {
        var (caps, slimes, goblins) = SharedManagers();
        for (var i = 0; i < MobConfig.MobNaturalCap; i++)
            goblins.Spawn(GoblinBody, ammo: 0);

        // Still in the goblin list (it is drawn until its death has played) but no longer counted
        goblins.Goblins[0].BeginDying();
        Assert.Equal(MobConfig.MobNaturalCap, goblins.Goblins.Count);
        Assert.True(caps.AllowsNaturalSpawn);

        RunSlimeRing(slimes, MobTestWorld.Surface(), HighCamera());
        Assert.Single(slimes.Slimes);
        Assert.False(caps.AllowsNaturalSpawn);
    }

    [Fact]
    public void AForcedSpawnPassesTheNaturalCapButNoKindPassesTheHardCap()
    {
        var (caps, slimes, goblins) = SharedManagers();
        for (var i = 0; i < MobConfig.MobNaturalCap; i++)
            slimes.Spawn(SlimeBody);

        Assert.NotNull(goblins.Spawn(GoblinBody, ammo: 0));
        Assert.True(caps.Living > MobConfig.MobNaturalCap);

        // Fill the rest with both kinds in turn
        for (var i = 0; i < 2 * MobConfig.MobHardCap && caps.ForcedRoom > 0; i++)
        {
            if (i % 2 == 0) slimes.Spawn(SlimeBody);
            else goblins.Spawn(GoblinBody, ammo: 0);
        }

        Assert.Equal(MobConfig.MobHardCap, slimes.LivingCount + goblins.LivingCount);
        Assert.Null(slimes.Spawn(SlimeBody));
        Assert.Null(goblins.Spawn(GoblinBody, ammo: 0));
        Assert.Equal(MobConfig.MobHardCap, caps.Living);

        // One death frees exactly one place, for whichever kind takes it
        slimes.Slimes[0].BeginDying();
        Assert.NotNull(goblins.Spawn(GoblinBody, ammo: 0));
        Assert.Null(slimes.Spawn(SlimeBody));
        Assert.Equal(MobConfig.MobHardCap, caps.Living);
    }

    [Fact]
    public void AMinibossWaitsOutTheFirstDaysAndKeepsItsDistanceFromAnother()
    {
        var caps = new MobCaps();
        var goblins = new GoblinManager(EntityRegistry.Require("goblin"), caps);
        var wildlife = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), caps);
        var here = new Vector3(0.5f, 100f, 0.5f);

        // A young world spawns none anywhere, however empty
        caps.WorldTime = MobConfig.MinibossGraceSeconds - 1.0;
        Assert.False(caps.AllowsMiniboss(here));
        caps.WorldTime = MobConfig.MinibossGraceSeconds;
        Assert.True(caps.AllowsMiniboss(here));

        // A plain mob nearby is no obstacle, a living miniboss of any kind is, out to the spacing
        Assert.NotNull(goblins.Spawn(here, ammo: 0));
        Assert.True(caps.AllowsMiniboss(here));
        var dire = wildlife.Spawn("dire_boar", here + new Vector3(MobConfig.MinibossSpacingBlocks - 1f, 0f, 0f), spawnIn: false);
        Assert.NotNull(dire);
        Assert.False(caps.AllowsMiniboss(here));
        Assert.False(goblins.AllowsMiniboss(here));
        Assert.True(caps.AllowsMiniboss(here - new Vector3(10f, 0f, 0f)));

        // A dying one no longer counts
        dire!.BeginDying();
        Assert.True(caps.AllowsMiniboss(here));

        // A chieftain counts the same way
        Assert.NotNull(goblins.SpawnChieftain(here, spawnIn: false));
        Assert.False(caps.AllowsMiniboss(here));
    }
}
