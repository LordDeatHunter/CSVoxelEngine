using System;
using System.Linq;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden.Puzzles;

/// <summary>
/// The water of the root channels on its way: it ends up where the grid's rule says, comes into a tile only from one that is
/// full, leaves what is cut off, and is the same however long the frames are.
/// </summary>
public sealed class ChannelFlowTests
{
    private const int Grids = 40;
    private const float Frame = 1f / 60f;
    // More than any grid takes to fill or drain
    private const float LongSeconds = 60f;

    private static void ForGrids(Action<ChannelGrid, byte[], byte[]> test)
    {
        for (var i = 0; i < Grids; i++)
        {
            var rng = new SplitMix64(SplitMix64.Hash(i, 3, 0x7A1));
            var (grid, first, solving) = ChannelGrid.Lay(3 + i % 3, 3 + i % 2, i % ChannelGrid.Sides, i % 3, (i + 1) % 3, rng);
            test(grid, first, solving);
        }
    }

    private static void TurnTo(ChannelFlow flow, byte[] turns)
    {
        for (var i = 0; i < turns.Length; i++)
        {
            var quarters = (turns[i] - flow.Turns[i]) & (ChannelGrid.Sides - 1);
            if (quarters != 0) flow.Turn(i, quarters);
        }
    }

    private static bool[] WetOf(ChannelGrid grid, ChannelFlow flow) => [.. Enumerable.Range(0, grid.Count).Select(flow.IsWet)];

    [Fact]
    public void The_water_ends_up_where_the_rule_says_whichever_way_it_was_let() => ForGrids((grid, first, solving) =>
    {
        var flow = new ChannelFlow(grid, first);
        foreach (var turns in new[] { solving, first, solving })
        {
            TurnTo(flow, turns);
            flow.Advance(LongSeconds);
            var wet = new bool[grid.Count];
            Assert.Equal(grid.Flood(turns, wet), flow.HasArrived);
            Assert.Equal(wet, WetOf(grid, flow));
            Assert.Equal(wet, WetOf(grid, new ChannelFlow(grid, turns)));
        }
    });

    [Fact]
    public void A_tile_fills_only_beside_a_full_one_and_the_root_drinks_last() => ForGrids((grid, first, solving) =>
    {
        var flow = new ChannelFlow(grid, first);
        TurnTo(flow, solving);
        var before = new float[grid.Count];
        for (var waited = 0f; !flow.HasArrived && waited < LongSeconds; waited += Frame)
        {
            for (var i = 0; i < grid.Count; i++) before[i] = flow[i].Fill;
            flow.Advance(Frame);
            for (var i = 0; i < grid.Count; i++)
            {
                if (flow[i].Fill <= before[i]) continue;
                Assert.False(flow.IsTurning(i));
                var isFromSpring = i == grid.SpringColumn && flow[i].Entry == ChannelGrid.Back;
                Assert.True(isFromSpring || (grid.TryNeighbor(i, flow[i].Entry, out var from) && flow[from].Fill >= 1f));
            }
            if (flow.Basin > 0f) Assert.Equal(1f, flow[grid.LastTile].Fill);
        }
        Assert.True(flow.HasArrived);
    });

    [Fact]
    public void Long_frames_and_short_ones_show_the_same_water() => ForGrids((grid, first, solving) =>
    {
        const float seconds = 2f;
        var (slow, fast) = (new ChannelFlow(grid, first), new ChannelFlow(grid, first));
        TurnTo(slow, solving);
        TurnTo(fast, solving);
        for (var i = 0; i < 20; i++) slow.Advance(seconds / 20);
        for (var i = 0; i < 300; i++) fast.Advance(seconds / 300);
        // The sums of the frames may part by a step
        const float step = 0.1f;
        for (var i = 0; i < grid.Count; i++) Assert.InRange(slow[i].Fill - fast[i].Fill, -step, step);
        Assert.InRange(slow.Basin - fast.Basin, -step, step);
    });

    [Fact]
    public void A_tile_turns_smoothly_from_where_it_lies_and_takes_its_water_along() => ForGrids((grid, _, solving) =>
    {
        var flow = new ChannelFlow(grid, solving);
        var entry = flow[grid.SpringColumn].Entry;
        flow.Turn(grid.SpringColumn, 1);
        Assert.Equal(-1f, flow[grid.SpringColumn].Offset, 3);
        Assert.True(flow[grid.SpringColumn].Fill > 0f);
        Assert.Equal((entry + 1) % ChannelGrid.Sides, flow[grid.SpringColumn].Entry);

        flow.Advance(Frame * 5);
        var offset = flow[grid.SpringColumn].Offset;
        Assert.InRange(offset, -0.999f, -0.001f);
        // Another click in the middle of it goes on from there
        flow.Turn(grid.SpringColumn, 1);
        Assert.InRange(flow[grid.SpringColumn].Offset, offset - 1.02f, offset - 0.98f);
        flow.Advance(LongSeconds);
        Assert.Equal(0f, flow[grid.SpringColumn].Offset);
    });

    [Fact]
    public void Only_water_that_runs_against_stone_leaks() => ForGrids((grid, first, _) =>
    {
        var flow = new ChannelFlow(grid, first);
        for (var tile = 0; tile < grid.Count; tile++)
            for (var side = 0; side < ChannelGrid.Sides; side++)
            {
                if (!flow.Leaks(tile, side)) continue;
                Assert.True(flow.IsWet(tile) && grid.Opens(tile, first[tile], side));
                Assert.False(grid.TryNeighbor(tile, side, out var next) && grid.Opens(next, first[next], side + ChannelGrid.Back));
            }
    });
}
