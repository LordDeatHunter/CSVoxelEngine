using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Tower;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Tower;

/// <summary>The bone piles (<see cref="SkeletonPileManager"/>).</summary>
public sealed class SkeletonPileManagerTests
{
    public SkeletonPileManagerTests() => TestContent.EnsureLoaded();

    // The highest tier raises the biggest pack, so a wave is more than one skeleton when the config allows it
    private const int Tier = MobConfig.TowerMaxTier;

    private static readonly (int X, int Y, int Z) LoadedPile = (8, 1, 8);

    private static readonly (int X, int Y, int Z)[] NoCells = [];

    private static EntityType Type => EntityRegistry.Require(Skeleton.EntityName);

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    private static StubTarget PlayerAt(float x, float z) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    // A tower whose every floor shares the band 0..6; only floor `tier` holds the pile
    private static TowerFloorState FloorWithPile((int X, int Y, int Z) pile, int tier = Tier)
    {
        var floors = new List<(int, int, IReadOnlyList<(int X, int Y, int Z)>, IReadOnlyList<(int X, int Y, int Z)>)>();
        for (var k = 0; k <= tier; k++)
            floors.Add((0, 6, k == tier ? new[] { pile } : NoCells, NoCells));
        return TowerRecord.Build((3, -2), 8, 8, 12, floors, hasSite: false).Floors[tier];
    }

    private static ChunkManager World() => StoneFloor();

    private static int PileCount => TowerDifficulty.PilesPerSpot(Tier);

    // One pile tick with room for `room` more living skeletons in the tower (no limit by default)
    private static int Raise(SkeletonPileManager piles, TowerFloorState floor, ChunkManager chunks, SkeletonManager skeletons,
        IReadOnlyList<IMobTarget> targets, int room = int.MaxValue) =>
        piles.Update(floor, chunks, skeletons, targets, ref room);

    [Fact]
    public void ARaisedPileNeverRaisesAgain()
    {
        var chunks = World();
        var skeletons = new SkeletonManager(Type);
        var floor = FloorWithPile(LoadedPile);
        var piles = new SkeletonPileManager();
        IMobTarget[] targets = [PlayerAt(8.5f, 11.5f)];

        var first = Raise(piles, floor, chunks, skeletons, targets);
        foreach (var skeleton in skeletons.Mobs) skeleton.TakeDamage(skeleton.Health);
        skeletons.Update(5f, chunks, new DropManager(), targets);
        var later = 0;
        for (var i = 0; i < 20; i++) later += Raise(piles, floor, chunks, skeletons, targets);

        Assert.Equal(PileCount, first + later + floor.CountPilesLeft());
        Assert.Equal(0, floor.Owed);
    }

    [Fact]
    public void PilesRaiseOnlyUpToTheRoomTheTowerHasLeftAndTheRestWait()
    {
        Assert.True(PileCount > 1, "the top floor lays out more than one pile");
        var chunks = World();
        var skeletons = new SkeletonManager(Type);
        var floor = FloorWithPile(LoadedPile);
        var piles = new SkeletonPileManager();
        IMobTarget[] targets = [PlayerAt(8.5f, 11.5f)];
        var room = PileCount - 1;

        var raised = piles.Update(floor, chunks, skeletons, targets, ref room);
        var full = Raise(piles, floor, chunks, skeletons, targets, room: 0);

        Assert.Equal(PileCount - 1, raised);
        Assert.Equal(0, room);
        Assert.Equal(0, full);
        // The one over the limit still lies as a pile, so its floor stays shut until it too is beaten
        Assert.Equal(1, floor.CountPilesLeft());
        Assert.Equal(1, Raise(piles, floor, chunks, skeletons, targets, room: 1));
    }

    [Fact]
    public void AnOwedSkeletonLiesAsAPileWhereItStoodAndRisesFromThere()
    {
        var chunks = World();
        var skeletons = new SkeletonManager(Type);
        var floor = FloorWithPile(LoadedPile);
        foreach (var pile in floor.Piles) pile.Raised = true;
        var spot = new Vector3(8.3f, 1f, 8.7f);
        floor.OwedPiles.Add(spot);
        var visible = new List<Vector3>();
        floor.CollectSpots(visible);
        Assert.Equal([spot], visible);

        Raise(new SkeletonPileManager(), floor, chunks, skeletons, [PlayerAt(8.5f, 11.5f)]);

        Assert.Equal(0, floor.Owed);
        var risen = Assert.Single(skeletons.Mobs);
        Assert.Equal(floor.Ref, risen.Floor);
        Assert.InRange(risen.Position.X, spot.X - 0.5f, spot.X + 0.5f);
    }

    [Fact]
    public void AnOwedPileStrandedUnderTheFloorsSlabRisesOnTheFloorAboveIt()
    {
        // A save kept eight owed piles 1.7 under the slab of the floor they belong to, in the headroom of the floor
        // below: no neighboring column is open there either, and the door above counted them forever
        var chunks = World();
        var chunk = chunks.Chunks[Vector3.Zero];
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 3, z, stone, 0);
        var skeletons = new SkeletonManager(Type);
        var floor = FloorWithPile(LoadedPile);
        foreach (var pile in floor.Piles) pile.Raised = true;
        floor.OwedPiles.Add(new Vector3(8.3f, 2.3f, 8.7f));

        Raise(new SkeletonPileManager(), floor, chunks, skeletons, [PlayerAt(8.5f, 11.5f)]);

        Assert.Equal(0, floor.Owed);
        var risen = Assert.Single(skeletons.Mobs);
        Assert.True(risen.Position.Y - MobConfig.SkeletonHeight * 0.5f > 3.9f, "the skeleton did not rise over the slab");
    }
}
