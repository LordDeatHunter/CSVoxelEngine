using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// How the Lost Garden's blocks go down in a player's hands: a staged flower is planted open and comes up as one item, a
/// stone whose stages are its turns points along the look, a curtain of vines hangs on the wall it is set against, and a
/// site-locked plant falls with its ground only where its site no longer locks it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenBlockPlacementTests : IDisposable
{
    private SupportTestWorld? _world;

    public GardenBlockPlacementTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    [Fact]
    public void ATallFlowerIsPlantedOpenAndEitherHalfGivesIt()
    {
        _world = new SupportTestWorld();
        _world.Load(4, _world.Top, 4);
        var flowers = BlockType.Types.Values.Where(t => t.UpperHalfId != 0 && BlockType.ById[t.UpperHalfId]!.PlacedStage != 0).ToArray();
        Assert.NotEmpty(flowers);
        var y = _world.Top + 1;
        foreach (var flower in flowers)
        foreach (var brokenAt in new[] { y, y + 1 })
        {
            Assert.True(_world.Place(flower.Id, new Vector3(4, _world.Top, 4), Vector3.UnitY));
            Assert.Equal((flower.Id, flower.UpperHalfId), (_world.IdAt(4, y, 4), _world.IdAt(4, y + 1, 4)));
            Assert.Equal(BlockType.ById[flower.UpperHalfId]!.PlacedStage, _world.StateAt(4, y + 1, 4));

            var before = _world.World.Drops.CountOf(flower.Id);
            Assert.True(_world.Break(4, brokenAt, 4));
            Assert.Equal((BlockType.Air, BlockType.Air), (_world.IdAt(4, y, 4), _world.IdAt(4, y + 1, 4)));
            Assert.Equal(before + 1, _world.World.Drops.CountOf(flower.Id));
        }
    }

    [Fact]
    public void AStoneWhoseStagesAreItsTurnsPointsAlongTheLook()
    {
        var turned = BlockType.Types.Values.Where(t => t.StageFromLook).ToArray();
        Assert.NotEmpty(turned);
        // Stage by stage, clockwise from the world's +x, as WorldGen/Garden/Puzzles/ChannelGrid counts the sides
        Vector3[] sides = [Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitX, -Vector3.UnitZ];
        foreach (var type in turned)
        foreach (var side in sides)
        foreach (var look in new[] { side, Vector3.Normalize(side - Vector3.UnitY * 1.5f) })
        {
            Assert.True(Placement.TryMount(type.Id, 0, Vector3.UnitY, fillsHitCell: false, look, out var id, out var state));
            Assert.Equal(type.Id, id);
            Assert.Equal(side, sides[state]);
        }
    }

    [Fact]
    public void AWallHungBlockHangsOnTheSideItIsSetAgainstAndNowhereElse()
    {
        _world = new SupportTestWorld();
        _world.Load(4, _world.Top, 4);
        var hung = BlockType.Types.Values.Where(t => t is { SupportAttached: true, HasItem: true }).ToArray();
        Assert.NotEmpty(hung);
        var wall = new Vector3(4, _world.Top + 2, 4);
        foreach (var type in hung)
        {
            Assert.False(Placement.TryMount(type.Id, 0, Vector3.UnitY, fillsHitCell: false, out _, out _));
            Assert.False(Placement.TryMount(type.Id, 0, -Vector3.UnitY, fillsHitCell: false, out _, out _));
            Assert.False(Placement.TryMount(type.Id, 0, Vector3.UnitX, fillsHitCell: true, out _, out _));

            foreach (var side in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
            {
                _world.Set((int)wall.X, (int)wall.Y, (int)wall.Z, _world.Stone);
                Assert.True(_world.Place(type.Id, wall, side));
                var cell = wall + side;
                Assert.Equal(type.Id, _world.IdAt((int)cell.X, (int)cell.Y, (int)cell.Z));
                Assert.True(BlockSupport.TryGetSupportCell(type.Id, _world.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z), cell, out var holder));
                Assert.Equal(wall, holder);

                // And it falls with that wall, giving itself
                var before = _world.World.Drops.CountOf(type.Id);
                Assert.True(_world.Break((int)wall.X, (int)wall.Y, (int)wall.Z));
                Assert.Equal(BlockType.Air, _world.IdAt((int)cell.X, (int)cell.Y, (int)cell.Z));
                Assert.Equal(before + 1, _world.World.Drops.CountOf(type.Id));
            }
        }
    }

    [Fact]
    public void ALockedPlantOutlivesItsGroundUntilItsSiteIsFree()
    {
        _world = new SupportTestWorld();
        _world.Load(4, _world.Top, 4);
        var plants = BlockType.Types.Values.Where(t => t is { SiteLocked: true, NeedsSupport: true }).ToArray();
        Assert.NotEmpty(plants);
        var locked = true;
        _world.Manager.SiteLock = (_, _, _) => locked;
        var y = _world.Top + 1;
        foreach (var plant in plants)
        {
            _world.Set(4, y, 4, _world.Stone);
            _world.Set(4, y + 1, 4, plant.Id);

            locked = true;
            Assert.True(_world.Break(4, y, 4));
            Assert.Equal(plant.Id, _world.IdAt(4, y + 1, 4));

            locked = false;
            _world.Set(4, y, 4, _world.Stone);
            var before = _world.World.Drops.CountOf(plant.Id);
            Assert.True(_world.Break(4, y, 4));
            Assert.Equal(BlockType.Air, _world.IdAt(4, y + 1, 4));
            Assert.Equal(before + 1, _world.World.Drops.CountOf(plant.Id));
        }
    }
}
