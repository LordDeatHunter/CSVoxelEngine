using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Fossils;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Museum;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Museum;

/// <summary>A museum pedestal in a live world: a fossil part is never lost nor doubled, whatever happens to the pedestal, and
/// nothing gets into the space over it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MuseumPedestalTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly Vector3 _anchor;

    public MuseumPedestalTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top + 1, 8);
        _world.Load(8, _world.Top + 4, 8);
        _anchor = new Vector3(6, _world.Top + 1, 5);
        foreach (var cell in Small.Multiblock!.CellsAt(0))
            _world.Set((int)_anchor.X + cell.X, (int)_anchor.Y + cell.Y, (int)_anchor.Z + cell.Z, cell.Cell.Id);
        Assert.True(_world.World.Edits.TryConvertMultiblock(_anchor + Vector3.UnitX, -Vector3.UnitZ, Small, Vector3.UnitZ));
        Pedestals.Update(0f, null);
    }

    public void Dispose() => _world.Dispose();

    private static BlockType Small => ContentRegistry.RequireBlock("small_pedestal");

    private static FossilSkeleton Raptor => FossilRegistry.All.First(skeleton => skeleton.PedestalId == Small.Id);

    private MuseumPedestals Pedestals => _world.World.Stations.Pedestals;

    private Pedestal Standing => Assert.Single(Pedestals.Standing);

    private IEnumerable<Vector3> Space => Small.Pedestal!.CellsAt(Small, _anchor, 0);

    private int Dropped(ushort id) => _world.World.Drops.Where(drop => drop.BlockId == id).Sum(drop => drop.Count);

    private void Click(bool crouched = false)
    {
        var player = _world.Player;
        player.Flags = crouched ? (byte)NetPlayerFlags.Sneaking : (byte)0;
        var eye = player.Context.Eye;
        player.Aim(eye, Vector3.Normalize(_anchor + new Vector3(1.5f, 0.5f, 1.5f) - eye));
        _world.World.RightClick.TryUseSelected(World.InteractionReach, player.Context, out _);
    }

    [Fact]
    public void PartsGoInOnceAndAllComeOutAgain()
    {
        var inventory = _world.Player.Inventory;
        foreach (var part in Raptor.Parts)
        {
            // Two of each: the second has no place to go and stays in the hand
            inventory.Add(part);
            inventory.Add(part);
            Assert.True(inventory.PickBlock(part));
            Click();
            Click();
            Assert.Equal(1, inventory.CountFor(part));
        }
        Assert.Equal(0, Raptor.MissingFrom(Pedestals.TryAt(_anchor, out var whole) ? whole.Bones : 0));

        Click(crouched: true);
        Click(crouched: true);
        foreach (var part in Raptor.Parts) Assert.Equal(2, inventory.CountFor(part) + Dropped(part));
    }

    [Fact]
    public void AnotherDinosaursPartStaysInTheHand()
    {
        var other = FossilRegistry.All.First(skeleton => skeleton.PedestalId != Small.Id).Parts[0];
        _world.Player.Inventory.Add(other);
        Assert.True(_world.Player.Inventory.PickBlock(other));
        Click();
        Assert.Equal(1, _world.Player.Inventory.CountFor(other));
        Assert.True(Pedestals.TryAt(_anchor, out var pedestal) && pedestal.Skeleton == null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryBoneComesBackOnceWhenThePlinthGoes(bool blasted)
    {
        foreach (var part in Raptor.Parts.Take(3)) Assert.True(Pedestals.TrySet(Standing, part));
        if (blasted)
            // A cell gone with no player and no hook, as a blast takes it; the rest of the plinth stands
            _world.Set((int)_anchor.X + 1, (int)_anchor.Y, (int)_anchor.Z + 1, BlockType.Air);
        else
            _world.Break((int)_anchor.X + 1, (int)_anchor.Y, (int)_anchor.Z + 1);
        for (var i = 0; i < 3; i++) Pedestals.Update(MuseumConfig.SweepSeconds, _world.World.DropSpawner);

        Assert.Empty(Pedestals.Standing);
        for (var i = 0; i < Raptor.Parts.Length; i++) Assert.Equal(i < 3 ? 1 : 0, Dropped(Raptor.Parts[i]));
        // None inside a block, where nobody could pick it up
        Assert.All(_world.World.Drops, drop => Assert.Equal(BlockType.Air,
            _world.IdAt((int)MathF.Floor(drop.Position.X), (int)MathF.Floor(drop.Position.Y), (int)MathF.Floor(drop.Position.Z))));
        Assert.All(Space, cell => Assert.Equal(BlockType.Air, _world.IdAt((int)cell.X, (int)cell.Y, (int)cell.Z)));
    }

    [Fact]
    public void WhatStandsOnItSurvivesTheSavedChunks()
    {
        foreach (var part in (ushort[])[Raptor.Parts[0], Raptor.Parts[^1]]) Assert.True(Pedestals.TrySet(Standing, part));
        Pedestals.Update(0f, null);
        var restored = new ChunkManager(null!);
        foreach (var chunk in _world.Manager.Chunks.Values)
        {
            var copy = new Chunk(null!, chunk.Position, generateBlockData: false);
            copy.RestoreFrom(chunk.TakeSnapshot(null));
            copy.IsBlockDataReady = true;
            restored.Chunks[chunk.Position] = copy;
        }
        var read = new MuseumPedestals(restored, null!);
        read.Update(0f, null);
        Assert.Equal(Standing, Assert.Single(read.Standing));
    }

    [Fact]
    public void NothingGetsIntoTheSpace()
    {
        var space = Small.Pedestal!.SpaceId;
        var over = _anchor + Vector3.UnitY;
        Assert.False(_world.Place(_world.Stone, _anchor, Vector3.UnitY));
        // From outside too, against a wall beside the space
        var beside = Space.OrderBy(cell => cell.X).First() - Vector3.UnitX;
        _world.Set((int)beside.X, (int)beside.Y, (int)beside.Z, _world.Stone);
        Assert.False(_world.Place(_world.Stone, beside, Vector3.UnitX));
        Assert.False(Placement.CanOccupy(space, 0));
        new FluidManager().SetCellImmediate(over, ContentRegistry.RequireBlock("water").Id, FluidState.Source, _world.Manager);
        Assert.False(_world.Break((int)over.X, (int)over.Y, (int)over.Z));
        Assert.All(Space, cell => Assert.Equal(space, _world.IdAt((int)cell.X, (int)cell.Y, (int)cell.Z)));
    }
}
