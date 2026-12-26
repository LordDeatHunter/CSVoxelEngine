using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>What brings the Lost Garden's hidden mobs out (a player who can be hurt, near and with nothing between; the
/// room's call; a pack mate; the plant cut away) and what does not, and the garrison's own cap, which takes nothing from
/// the natural spawns.</summary>
public sealed class GardenMobManagerTests
{
    private const float Dt = 1f / 30f;

    private readonly ChunkManager _chunks;
    private readonly DropManager _drops = new();
    private readonly MobCaps _caps = new();
    private readonly GardenMobManager _manager;

    public GardenMobManagerTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        _manager = new GardenMobManager(_chunks, EntityRegistry.TryGet, _caps);
    }

    private GardenMob Raise(string name, float x, float z = 8.5f)
    {
        Assert.True(_manager.TrySpawn(name, new Vector3(x, 1f, z), out var mob));
        return mob!;
    }

    private static StubTarget PlayerAt(float x, float z = 8.5f) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    private void Run(IMobTarget target, float seconds = 1f)
    {
        for (var t = 0f; t < seconds; t += Dt) _manager.Update(Dt, _drops, [target]);
    }

    [Fact]
    public void OnlyANearPlayerWhoCanBeHurtAndHasAClearLineWakesAStatue()
    {
        var statue = Raise(WokenStatue.EntityName, 8.5f);
        Assert.False(statue.Animation.IsActionPlaying, "a hidden statue popped into place");
        var at = statue.Position;
        var near = GardenMobConfig.StatueWakeRadius * 0.6f;

        Run(PlayerAt(8.5f + GardenMobConfig.StatueWakeRadius + 2f));
        Assert.True(statue.IsConcealed, "a far player woke it");
        var ghost = PlayerAt(8.5f + near);
        ghost.IsFlying = true;
        Run(ghost);
        Assert.True(statue.IsConcealed, "a player who cannot be hurt woke it");

        var chunk = _chunks.Chunks[Vector3.Zero];
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var y = 1; y <= 4; y++)
        for (var z = 5; z <= 11; z++)
            chunk.SetBlockRaw(10, y, z, stone, 0);
        Run(PlayerAt(8.5f + near));
        Assert.True(statue.IsConcealed, "a player behind a wall woke it");
        Assert.True(Vector3.Distance(at, statue.Position) < 0.05f, "a hidden statue moved");

        Run(PlayerAt(8.5f - near), Dt);
        Assert.False(statue.IsConcealed);
    }

    [Fact]
    public void AHeldThornlingStaysDownForAPlayerAndItsPackUntilItIsCalledOrStruck()
    {
        var held = Raise(Thornling.EntityName, 8.5f);
        var alsoHeld = Raise(Thornling.EntityName, 6.5f);
        held.IsHeld = alsoHeld.IsHeld = true;

        Run(PlayerAt(9.5f), 0.5f);
        Assert.Equal(0, _manager.WakeWithin(held.Position, 6f));
        Assert.True(held.IsConcealed && alsoHeld.IsConcealed, "a held thornling came out by itself");

        held.Wake();
        alsoHeld.TakeDamage(1);
        Assert.False(held.IsConcealed || alsoHeld.IsConcealed, "a held thornling could not be brought out");
    }

    [Fact]
    public void TheRoomsCallWakesEverythingHiddenWithinItsReach()
    {
        var inside = Raise(WokenStatue.EntityName, 4.5f);
        var alsoInside = Raise(Thornling.EntityName, 6.5f);
        var outside = Raise(WokenStatue.EntityName, 25.5f);

        Assert.Equal(2, _manager.WakeWithin(inside.Position, 6f));
        Assert.False(inside.IsConcealed);
        Assert.False(alsoInside.IsConcealed);
        Assert.True(outside.IsConcealed);
    }

    [Fact]
    public void AThornlingThatJumpsUpCallsItsPackAndNothingElse()
    {
        var first = Raise(Thornling.EntityName, 0.5f);
        var mate = Raise(Thornling.EntityName, 0.5f + GardenMobConfig.ThornlingPackWakeRadius * 0.7f);
        var statue = Raise(WokenStatue.EntityName, 0.5f + GardenMobConfig.ThornlingPackWakeRadius * 0.7f, 10.5f);
        var stranger = Raise(Thornling.EntityName, 0.5f + GardenMobConfig.ThornlingPackWakeRadius * 3f);

        first.Wake();
        Run(PlayerAt(-14.5f), Dt * 2f);
        Assert.False(mate.IsConcealed);
        Assert.True(statue.IsConcealed);
        Assert.True(stranger.IsConcealed);
    }

    [Fact]
    public void CuttingThePlantItHidesInWakesAThornling()
    {
        var plant = ContentRegistry.RequireBlock("fern").Id;
        Assert.True(MawBody.IsPlant(plant));
        var chunk = _chunks.Chunks[Vector3.Zero];
        chunk.SetBlockRaw(8, 1, 8, plant, 0);
        var covered = Raise(Thornling.EntityName, 8.5f);
        var bare = Raise(Thornling.EntityName, 8.5f, 27.5f);
        var watcher = PlayerAt(-10.5f);
        watcher.IsFlying = true;

        Run(watcher);
        Assert.True(covered.IsConcealed);
        chunk.SetBlockRaw(8, 1, 8, 0, 0);
        Run(watcher);
        Assert.False(covered.IsConcealed);
        Assert.True(bare.IsConcealed, "one with no plant over it has nothing to be cut out of");
    }

    [Fact]
    public void TheGarrisonStopsAtItsOwnCapAndLeavesTheNaturalSpawnsTheirRoom()
    {
        var raised = 0;
        while (raised < 1000 && _manager.TrySpawn(MossBoar.EntityName, new Vector3(8.5f, 1f, 8.5f))) raised++;
        Assert.Equal(GardenMobConfig.MaxAlive, raised);
        Assert.Equal(raised, _manager.LivingCount);
        Assert.True(raised > MobConfig.MobNaturalCap);
        Assert.True(_caps.AllowsNaturalSpawn);
        Assert.False(_manager.TrySpawn("no_such_mob", new Vector3(8.5f, 1f, 8.5f)));
    }

    [Fact]
    public void AGarrisonIsLetGoOnlyOnceEveryPlayerIsFarOffAndDropsNothing()
    {
        var statue = Raise(WokenStatue.EntityName, 8.5f);
        Run(PlayerAt(8.5f + GardenMobConfig.DespawnRadiusBlocks * 0.5f), 3f);
        Assert.False(statue.IsDying);
        Run(PlayerAt(8.5f + GardenMobConfig.DespawnRadiusBlocks + 10f), GardenMobConfig.StatueDeathSeconds + 2f);
        Assert.Empty(_manager.Mobs);
        Assert.Empty(_drops.Drops);
    }

    [Fact]
    public void ABosssCallIsAnsweredWhereItsMobFitsHoweverFullTheRoomsAre()
    {
        while (_manager.TrySpawn(MossBoar.EntityName, new Vector3(8.5f, 1f, 8.5f)))
        {
        }

        Assert.IsType<MossBoar>(_manager.Summon(new GardenCall(MossBoar.EntityName, new Vector3(4.5f, 1f, 4.5f))));
        var bloom = Assert.IsType<SpitterBloom>(_manager.Summon(new GardenCall(SpitterBloom.EntityName, new Vector3(6.5f, 1f, 4.5f))));
        Assert.Equal(GardenFace.Floor, bloom.Face);
        // Nothing that stands comes in over nothing, and nothing at all inside a block
        Assert.Null(_manager.Summon(new GardenCall(SpitterBloom.EntityName, new Vector3(6.5f, 5f, 4.5f))));
        Assert.Null(_manager.Summon(new GardenCall(MossBoar.EntityName, new Vector3(6.5f, 5f, 4.5f))));
        Assert.Null(_manager.Summon(new GardenCall(DriftSpore.EntityName, new Vector3(6.5f, 0.2f, 4.5f))));
    }

    [Fact]
    public void AThrownSporeFliesOffThenKeepsToTheHeightItWasCalledFor()
    {
        var from = new Vector3(0.5f, 4f, 8.5f);
        var spore = Assert.IsType<DriftSpore>(_manager.Summon(new GardenCall(DriftSpore.EntityName, from, 3f, new Vector3(14f, 2f, 0f))));
        var watcher = PlayerAt(8.5f, 24.5f);
        watcher.IsFlying = true;
        Run(watcher, GardenMobConfig.SporeThrownSeconds);
        Assert.True(spore.Position.X - from.X > 4f, $"it only got to {spore.Position}");
        Run(watcher, 14f);
        Assert.InRange(spore.Position.Y, 3f - GardenMobConfig.SporeHeightBandBlocks, 3f + GardenMobConfig.SporeHeightBandBlocks);
    }
}
