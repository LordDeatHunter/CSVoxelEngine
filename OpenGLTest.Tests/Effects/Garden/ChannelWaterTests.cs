using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Effects.Garden;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.Effects.Garden;

/// <summary>
/// The water drawn in the root channels: it lies in the grooves, under the floor and within its cell, there is more of it the
/// farther it has run, none in a dry tile, and a tile that turns takes its water round and up with it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ChannelWaterTests
{
    // The face index of a normal that looks up
    private const int Up = 4;

    private static void WithRoom(Action<LiveRootChannels> test) => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var room = TestGardens.MadeUp(200).SelectMany(s => s.Furniture.Puzzles).First(p => p.Kind is RootChannels);
        test((LiveRootChannels)room.Kind.Wake(room));
    });

    private static void LetThrough(LiveRootChannels live)
    {
        var solving = ChannelGrid.SolvingTurnsOf(live.Room);
        for (var i = 0; i < solving.Length; i++)
        {
            var quarters = (solving[i] - live.Flow.Turns[i]) & (ChannelGrid.Sides - 1);
            if (quarters != 0) live.Flow.Turn(i, quarters);
        }
    }

    // The ground the water of a tile covers
    private static float AreaOf(LiveRootChannels live, int tile)
    {
        var water = new ChannelWater();
        water.AddTile(Vector3.Zero, live, tile);
        var area = 0f;
        for (var i = 0; i < water.Indices.Count; i += 3)
        {
            var (a, b, c) = (At(i), At(i + 1), At(i + 2));
            area += MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2f;
        }
        return area;

        Vector2 At(int index)
        {
            var p = water.Vertices[(int)water.Indices[index]].Position;
            return new Vector2(p.X, p.Z);
        }
    }

    [Fact]
    public void Water_at_rest_lies_in_its_cell_between_the_bed_and_the_floor() => WithRoom(live =>
    {
        LetThrough(live);
        for (var frame = 0; frame < 600; frame++)
        {
            live.Mirror(1f / 60f);
            var water = new ChannelWater();
            for (var i = 0; i < live.Grid.Count; i++)
                if (!live.Flow.IsTurning(i)) water.AddTile(Vector3.Zero, live, i);
            water.AddSpring(Vector3.Zero, live);
            water.AddBasin(Vector3.Zero, live);
            Assert.All(water.Vertices, v =>
            {
                Assert.InRange(v.Position.X, -0.001f, 1.001f);
                Assert.InRange(v.Position.Z, -0.001f, 1.001f);
                Assert.InRange(v.Position.Y / ChannelWater.HeightSteps, ChannelWater.Bed / 16f, 0.999f);
                // Off a whole number the sea's waves would raise it out of its groove
                Assert.Equal(MathF.Round(v.Position.Y), v.Position.Y);
            });
            Assert.Equal(water.Indices.Count, water.Patches.Sum(p => p.IndexCount));
        }
        Assert.True(live.Flow.HasArrived);
    });

    [Fact]
    public void A_filling_tile_shows_ever_more_water_and_a_dry_one_none() => WithRoom(live =>
    {
        LetThrough(live);
        var seen = new float[live.Grid.Count];
        for (var frame = 0; frame < 600; frame++)
        {
            live.Mirror(1f / 60f);
            for (var i = 0; i < seen.Length; i++)
            {
                var area = AreaOf(live, i);
                Assert.Equal(live.Flow[i].Fill > 0f, area > 0f);
                if (live.Flow.IsFed(i)) Assert.True(area >= seen[i] - 0.001f, $"the water of tile {i} draws back while it fills");
                seen[i] = area;
            }
        }
    });

    [Fact]
    public void A_turning_tile_is_out_of_the_floor_and_comes_to_rest_in_it() => WithRoom(live =>
    {
        Assert.Equal(0f, ChannelView.LiftOf(1f), 3);
        Assert.Equal(0f, ChannelView.LiftOf(0f), 3);
        Assert.True(ChannelView.LiftOf(-0.5f) > 0f);

        // A quarter clockwise from above, +x toward +z, as the turns count
        var corner = Vector3.Transform(new Vector3(0.5f, 0f, 0f), ChannelView.PoseOf(Vector3.Zero, 1f)) - new Vector3(0.5f, 0.5f, 0.5f);
        Assert.InRange(Vector3.Distance(corner, new Vector3(0f, 0f, 0.5f)), 0f, 0.001f);
        // Its water goes the same way round: the middle of the tile's own opening stays over it
        LetThrough(live);
        for (var i = 0; i < 1200; i++) live.Mirror(1f / 60f);
        var tile = live.Grid.SpringColumn;
        var before = MeanOf(live, tile);
        live.Flow.Turn(tile, 1);
        Assert.InRange(Vector2.Distance(before, MeanOf(live, tile)), 0f, 0.02f);
    });

    // The middle of the surface's corners
    private static Vector2 MeanOf(LiveRootChannels live, int tile)
    {
        var water = new ChannelWater();
        water.AddTile(Vector3.Zero, live, tile);
        // Its ends show while it turns; the surface alone is the same
        var tops = water.Vertices.Where(v => (v.Normal & 7) == Up).ToList();
        return new Vector2(tops.Average(v => v.Position.X), tops.Average(v => v.Position.Z));
    }
}
