using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.WorldGen.Ents;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Ents;

/// <summary>
/// The forest ents' sites come alive (<see cref="EntGrove"/>): one tree stands asleep on a site while somebody is near, and
/// is gone without a trace when nobody is; it needs loaded ground; and a slain one never comes back, across a save.
/// </summary>
public sealed class EntGroveTests
{
    private const float Tick = ForestEntConfig.RaiseCheckSeconds + 0.1f;

    // A site on the test floor (y = 0 is its ground), looking along -x
    private static readonly EntSite Site = new(0, 0, 8, 8, 0, 1);

    private sealed class Fixture
    {
        public readonly ForestEntManager Ents;
        public readonly ChunkManager Chunks;
        public readonly EntGrove Grove;
        private readonly DropManager _drops = new();

        public Fixture(ChunkManager? chunks = null)
        {
            TestContent.EnsureLoaded();
            Chunks = chunks ?? MobTestWorld.WideFloor(ContentRegistry.RequireBlock("grass").Id);
            Ents = new ForestEntManager(EntityRegistry.Require(ForestEnt.EntityName));
            Grove = new EntGrove(Ents, static (x, z) => (x, z) == (Site.CellX, Site.CellZ) ? Site : null);
        }

        public void Update(IMobTarget target, float seconds = Tick)
        {
            Grove.Update(seconds, Chunks, [target]);
            Ents.Update(0.05f, Chunks, _drops, [target]);
        }

        public void Kill(ForestEnt ent, IMobTarget target)
        {
            ent.Slay();
            for (var t = 0f; t < EntDeathConfig.Seconds + 1f && Ents.Mobs.Count > 0; t += 0.05f) Update(target, 0f);
        }
    }

    private static StubTarget At(float away) => new(StubTarget.EyeAt(Site.Feet + new Vector3(away, 0f, 0f)));

    [Fact]
    public void ASiteNearSomebodyHoldsOneTreeAsleepOnItsPlace()
    {
        var fixture = new Fixture();
        // Somebody only looking for it from the air sees it too
        var flying = At(20f);
        flying.IsFlying = true;
        for (var i = 0; i < 4; i++) fixture.Update(flying);
        var ent = Assert.Single(fixture.Ents.Mobs);
        Assert.True(ent.Dormant);
        Assert.Equal(Site.Feet, ent.Home);
        Assert.True(Vector3.Distance(Site.Feet, ent.Feet) < 0.01f);
        // It looks the way its site says
        Assert.Equal(Site.Front.X, ent.Heading.X, 3);
        Assert.Equal(Site.Front.Z, ent.Heading.Z, 3);
    }

    [Fact]
    public void AnAcornOnOpenSoilGrowsATreeNothingHurtsThatThenWakesByItself()
    {
        var fixture = new Fixture();
        var planter = At(6f);
        var (x, z) = (Site.X + 3, Site.Z);
        // No room under a roof
        fixture.Chunks.ChunkAt(x, 8, z)!.SetBlockRaw(x, 8, z, ContentRegistry.RequireBlock("cobblestone").Id, 0);
        Assert.Null(fixture.Ents.Plant(fixture.Chunks, x, 0, z, [planter]));
        fixture.Chunks.ChunkAt(x, 8, z)!.SetBlockRaw(x, 8, z, BlockType.Air, 0);

        var ent = fixture.Ents.Plant(fixture.Chunks, x, 0, z, [planter])!;
        Assert.False(fixture.Ents.CanPlantAt(fixture.Chunks, x, 0, z));
        fixture.Update(planter, 0f);
        ent.TakeDamage(ent.ScaleDamage(50, planter.Eye));
        fixture.Update(planter, 0f);
        Assert.True(ent.Dormant && ent.Sprouting);
        Assert.Equal(ent.MaxHealth, ent.Health);

        for (var t = 0f; t < ForestEntConfig.SproutSeconds + 1f; t += 0.05f) fixture.Update(planter, 0f);
        Assert.False(ent.Dormant || ent.Sprouting);
    }

    [Fact]
    public void NobodyNearRaisesNoneAndOneLeftAsleepIsSetAsideAndRaisedAgain()
    {
        var fixture = new Fixture();
        var far = At(ForestEntConfig.SetAsideBlocks + 10f);
        fixture.Update(far);
        Assert.Empty(fixture.Ents.Mobs);

        fixture.Update(At(20f));
        Assert.Single(fixture.Ents.Mobs);
        fixture.Update(far);
        Assert.Empty(fixture.Ents.Mobs);
        Assert.False(fixture.Grove.IsSlain(Site.CellX, Site.CellZ));

        fixture.Update(At(20f));
        Assert.Single(fixture.Ents.Mobs);
    }

    [Fact]
    public void NoneIsRaisedWhereItsGroundIsNotLoaded()
    {
        var fixture = new Fixture(new ChunkManager(null!));
        fixture.Update(At(20f));
        Assert.Empty(fixture.Ents.Mobs);
    }

    [Fact]
    public void NoneGrowsThroughWhatSomebodyBuiltOnItsPlace()
    {
        var fixture = new Fixture();
        fixture.Chunks.Chunks[Vector3.Zero].SetBlockRaw(Site.X, 2, Site.Z, ContentRegistry.RequireBlock("stone").Id, 0);
        fixture.Update(At(20f));
        Assert.Empty(fixture.Ents.Mobs);
    }

    [Fact]
    public void ASlainOneNeverComesBackAcrossASave()
    {
        var fixture = new Fixture();
        var player = At(20f);
        fixture.Update(player);
        Assert.Null(fixture.Grove.Capture());
        fixture.Kill(Assert.Single(fixture.Ents.Mobs), player);
        Assert.Empty(fixture.Ents.Mobs);
        fixture.Update(player);
        Assert.Empty(fixture.Ents.Mobs);

        var loaded = new Fixture();
        loaded.Grove.Restore(fixture.Grove.Capture());
        Assert.True(loaded.Grove.IsSlain(Site.CellX, Site.CellZ));
        loaded.Update(player);
        Assert.Empty(loaded.Ents.Mobs);
    }

    [Fact]
    public void OnePlacedByHandCountsForNoSite()
    {
        var fixture = new Fixture();
        var player = At(20f);
        var placed = fixture.Ents.Raise(Site.Feet + new Vector3(10f, 0f, 0f), 0f)!;
        fixture.Kill(placed, player);
        Assert.Null(fixture.Grove.Capture());
        fixture.Update(player);
        Assert.Single(fixture.Ents.Mobs);
    }
}
