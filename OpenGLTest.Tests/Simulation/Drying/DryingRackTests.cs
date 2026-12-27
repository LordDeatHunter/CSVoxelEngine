using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Drying;

/// <summary>
/// The drying rack's rules: a thing it dries goes on a bare peg, one a click, until every peg is taken; each peg dries on
/// its own clock while the rack stands in the open, waits under a roof without losing any of it, and turns into its result;
/// any hand takes the dry ones off, only an empty one the fresh. A gone rack drops what hung on it, fresh as fresh and dry
/// as dry, and a rack survives a save and the wire.
/// </summary>
public sealed class DryingRackTests
{
    public DryingRackTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Cell = new(4, 2, 4);

    private static BlockType RackBlock => BlockType.Types.Values.First(b => b.Drying != null);

    private static DryingProfile Profile => RackBlock.Drying!;

    private static DryingRecipe Recipe => Profile.Recipes[0];

    private static DryingRackManager Ready()
    {
        var racks = new DryingRackManager();
        Assert.True(racks.Ensure(Cell, RackBlock.Id));
        return racks;
    }

    private static RackState State(DryingRackManager racks) => racks.StateAt(4, 2, 4)!;

    private static DryingRackManager Hung(int count)
    {
        var racks = Ready();
        for (var i = 0; i < count; i++)
        {
            Assert.True(racks.TryUse(Cell, Recipe.InputId, out var use));
            Assert.Equal(new RackUse(true), use);
        }
        return racks;
    }

    // A rack standing in a loaded area, and the area
    private static ChunkManager Standing()
    {
        var (chunks, _) = MeshTestWorld.WalledArea();
        chunks.Chunks[Vector3.Zero].SetBlockRaw(4, 2, 4, RackBlock.Id, 0);
        for (var y = 3; y < Chunk.Size; y++) chunks.Chunks[Vector3.Zero].SetBlockRaw(4, y, 4, BlockType.Air, 0);
        return chunks;
    }

    [Fact]
    public void EveryPegTakesOneThingAndAFullRackRefusesMore()
    {
        var racks = Hung(Profile.PegCount);
        Assert.All(State(racks).Pegs, p => Assert.Equal(Recipe.InputId, p.InputId));
        Assert.False(racks.TryUse(Cell, Recipe.InputId, out _));
    }

    [Fact]
    public void WhatTheRackDoesNotDryStaysInTheHand()
    {
        var racks = Hung(1);
        Assert.False(racks.TryUse(Cell, ContentRegistry.RequireItem("coal").Id, out _));
        Assert.False(racks.TryUse(Cell, Recipe.ResultId, out _));
    }

    [Fact]
    public void EachPegDriesOnItsOwnClock()
    {
        var racks = Hung(1);
        var state = State(racks);
        DryingRules.Step(state, Recipe.Seconds * 0.6f);
        Assert.True(racks.TryUse(Cell, Recipe.InputId, out _));
        DryingRules.Step(state, Recipe.Seconds * 0.6f);

        Assert.True(state.IsDry(0));
        Assert.False(state.IsDry(1));
        Assert.Equal(Recipe.ResultId, state.ItemOn(0));
        Assert.Equal(Recipe.InputId, state.ItemOn(1));
    }

    [Fact]
    public void AnyHandTakesTheDryOnesAndOnlyAnEmptyOneTheFresh()
    {
        var racks = Hung(2);
        var state = State(racks);
        DryingRules.Step(state, Recipe.Seconds);
        Assert.True(racks.TryUse(Cell, Recipe.InputId, out _));

        Assert.True(racks.TryUse(Cell, ContentRegistry.RequireItem("coal").Id, out var dry));
        Assert.Equal(new RackUse(false, Recipe.ResultId, 2), dry);
        Assert.False(racks.TryUse(Cell, ContentRegistry.RequireItem("coal").Id, out _));
        Assert.True(racks.TryUse(Cell, 0, out var fresh));
        Assert.Equal(new RackUse(false, Recipe.InputId, 1), fresh);
        Assert.True(state.IsEmpty);
        Assert.False(racks.TryUse(Cell, 0, out _));
    }

    [Fact]
    public void ARoofPausesTheDryingAndLosesNoneOfIt()
    {
        var chunks = Standing();
        var racks = Hung(1);
        var drops = new DropManager();
        void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.5f) racks.Update(0.5f, chunks, drops, WeatherState.Clear);
        }

        Run(Recipe.Seconds * 0.5f);
        var half = State(racks).Pegs[0].Seconds;
        Assert.True(half > 0f);

        chunks.Chunks[Vector3.Zero].SetBlockRaw(4, 6, 4, ContentRegistry.RequireBlock("stone").Id, 0);
        Run(Recipe.Seconds * 2f);
        Assert.InRange(State(racks).Pegs[0].Seconds, half, half + 2f * DryingConfig.AirCheckSeconds);
        Assert.False(State(racks).IsDry(0));

        // Leaves let the air through
        chunks.Chunks[Vector3.Zero].SetBlockRaw(4, 6, 4, ContentRegistry.RequireBlock("oak_leaves").Id, 0);
        Run(Recipe.Seconds);
        Assert.True(State(racks).IsDry(0));
    }

    [Fact]
    public void AGoneRackDropsWhatHungOnItAsItWas()
    {
        var racks = Hung(2);
        DryingRules.Step(State(racks), Recipe.Seconds);
        Assert.True(racks.TryUse(Cell, Recipe.InputId, out _));

        var (chunks, _) = MeshTestWorld.WalledArea();
        var drops = new DropManager();
        racks.Update(0.1f, chunks, drops, WeatherState.Clear);

        Assert.Equal(2, drops.Drops.CountOf(Recipe.ResultId));
        Assert.Equal(1, drops.Drops.CountOf(Recipe.InputId));
        Assert.Null(racks.StateAt(4, 2, 4));
    }

    [Fact]
    public void ARackSurvivesASaveAndTheWire()
    {
        var racks = Hung(1);
        DryingRules.Step(State(racks), Recipe.Seconds);
        Assert.True(racks.TryUse(Cell, Recipe.InputId, out _));
        DryingRules.Step(State(racks), Recipe.Seconds * 0.25f);
        var expected = Enumerable.Range(0, Profile.PegCount).Select(State(racks).ItemOn).ToArray();

        var saved = new DryingRackManager();
        Assert.Equal(0, saved.Restore(racks.Capture()));
        Assert.Equal(expected, Enumerable.Range(0, Profile.PegCount).Select(State(saved).ItemOn));
        Assert.Equal(State(racks).Pegs[1], State(saved).Pegs[1]);

        using var writer = new PacketWriter(NetMessage.StationState);
        racks.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        var mirror = new DryingRackManager();
        mirror.ReadNet(reader);
        Assert.Equal(State(racks).Pegs, State(mirror).Pegs);
    }

    [Fact]
    public void ASavedRackWhoseFieldsDoNotFitTogetherIsDropped()
    {
        var saved = Hung(1).Capture();
        saved[0].Seconds = [1f];
        var racks = new DryingRackManager();
        Assert.Equal(1, racks.Restore(saved));
        Assert.False(racks.HasAny);
    }
}
