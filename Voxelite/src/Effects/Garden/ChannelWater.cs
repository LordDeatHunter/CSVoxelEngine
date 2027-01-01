using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Effects.Garden;

/// <summary>
/// The water in the grooves of the root channels as geometry: for each tile its surface from the side the water comes in by
/// as far as it has run (<see cref="ChannelTileFlow"/>), with the face it runs on by and one wherever the groove goes on dry,
/// and the pools of the spring and of the root's basin. The vertices are the world shader's water. Its measures, in
/// sixteenths of a block, follow the models of tools/generate-garden-channel-art.py. GL-free; <c>ChannelPass</c> draws it.
/// </summary>
internal sealed class ChannelWater
{
    /// <summary>The steps of a vertex's height to a block: a water vertex off a whole number would be raised by the waves of
    /// the open sea, so the heights are whole and the draw scales them down.</summary>
    internal const int HeightSteps = 256;

    // The floor of the grooves, and the water's surface at its highest
    internal const float Bed = 10f;
    internal const float Surface = 14f;
    // Half a groove's width, and the edge of the cell
    internal const float HalfWidth = 3f;
    private const float Edge = 8f;
    // The spring's pool, and the moat of the basin from the planter's foot to the frame
    private const float PoolHalf = 5f;
    private const float MoatInner = 4f;
    private const float MoatOuter = 7f;
    // How strongly fed water runs, and what is cut off
    private const float RunningFlow = 0.8f;
    private const float DrainingFlow = 0.25f;
    private const byte WaterAlpha = 254;

    private static readonly UvRect Still = UvRect.Tile(0);

    private readonly ushort _layer = TextureAtlas.TileOf("water_still");
    private float _cos = 1f;
    private float _sin;

    /// <summary>The water of one cell: where the cell is, and its share of <see cref="Indices"/>.</summary>
    internal readonly record struct Patch(Vector3 Origin, int FirstIndex, int IndexCount);

    /// <summary>The vertices, each relative to its patch's cell: across in blocks, up in <see cref="HeightSteps"/>.</summary>
    internal List<Vertex> Vertices { get; } = [];
    internal List<uint> Indices { get; } = [];
    internal List<Patch> Patches { get; } = [];

    internal void Clear()
    {
        Vertices.Clear();
        Indices.Clear();
        Patches.Clear();
    }

    /// <summary>The water in a tile whose cell is at <paramref name="origin"/>; nothing in a dry one. While the tile turns,
    /// its water goes round and up with it.</summary>
    internal void AddTile(Vector3 origin, LiveRootChannels live, int tile)
    {
        var (grid, flow, water) = (live.Grid, live.Flow, live.Flow[tile]);
        if (water.Fill <= 0f || water.Level <= 0f) return;
        var first = Indices.Count;
        (_sin, _cos) = MathF.SinCos(water.Offset * (MathF.PI / 2f));
        var height = HeightAt(water.Level);
        var strength = flow.IsFed(tile) ? RunningFlow : DrainingFlow;
        // A tile is as long as its two halves: to the middle's far side, then out by every other opening at once
        var run = water.Fill * 2f * Edge;
        var toMiddle = MathF.Min(run, Edge + HalfWidth);
        var entry = grid.WorldSideOf(water.Entry);
        var entryHeight = flow.IsFed(tile) ? HeightAt(LevelBefore(live, tile, water.Entry)) : height;
        Top(entry, Edge, entryHeight, Edge - MathF.Min(run, Edge - HalfWidth), height, -strength);
        if (toMiddle > Edge - HalfWidth) Top(entry, HalfWidth, height, Edge - toMiddle, height, -strength);
        if (run < Edge + HalfWidth) Face(entry, Edge - toMiddle, height, -1f);
        if (GoesOnDry(live, tile, water.Entry)) Face(entry, Edge, entryHeight, 1f);
        for (var side = 0; side < ChannelGrid.Sides; side++)
        {
            if (side == water.Entry || run <= Edge + HalfWidth || !grid.Opens(tile, flow.Turns[tile], side)) continue;
            var (way, end) = (grid.WorldSideOf(side), run - Edge);
            Top(way, HalfWidth, height, end, height, strength);
            if (end < Edge || GoesOnDry(live, tile, side)) Face(way, end, height, 1f);
        }
        Close(first, origin + new Vector3(0f, ChannelView.LiftOf(water.Offset), 0f));
    }

    /// <summary>The spring's pool and its one outlet, always full.</summary>
    internal void AddSpring(Vector3 origin, LiveRootChannels live)
    {
        var first = Indices.Count;
        (_sin, _cos) = (0f, 1f);
        var (grid, flow, along) = (live.Grid, live.Flow, live.Grid.WorldSideOf(ChannelGrid.Ahead));
        Sheet(-PoolHalf, -PoolHalf, PoolHalf, PoolHalf, Surface, WayOf(along) * DrainingFlow);
        Top(along, PoolHalf, Surface, Edge, Surface, RunningFlow);
        var tile = grid.SpringColumn;
        if (flow.IsTurning(tile) || (grid.Opens(tile, flow.Turns[tile], ChannelGrid.Back) && flow[tile].Level <= 0f))
            Face(along, Edge, Surface, 1f);
        Close(first, origin);
    }

    /// <summary>The water that has gathered round the foot of the root's planter; nothing before any came.</summary>
    internal void AddBasin(Vector3 origin, LiveRootChannels live)
    {
        if (live.Flow.Basin <= 0f) return;
        var first = Indices.Count;
        (_sin, _cos) = (0f, 1f);
        var height = HeightAt(live.Flow.Basin);
        var back = live.Grid.WorldSideOf(ChannelGrid.Back);
        var last = live.Grid.LastTile;
        Top(back, Edge, live.Flow.IsFed(last) ? HeightAt(live.Flow[last].Level) : height, MoatOuter, height, -RunningFlow);
        var drift = -WayOf(back) * DrainingFlow;
        Sheet(-MoatOuter, -MoatOuter, MoatOuter, -MoatInner, height, drift);
        Sheet(-MoatOuter, MoatInner, MoatOuter, MoatOuter, height, drift);
        Sheet(-MoatOuter, -MoatInner, -MoatInner, MoatInner, height, drift);
        Sheet(MoatInner, -MoatInner, MoatOuter, MoatInner, height, drift);
        Close(first, origin);
    }

    /// <summary>How far from the middle of its cell the water of a filling tile has come, along the world, in blocks.</summary>
    internal static Vector3 FrontOf(ChannelGrid grid, in ChannelTileFlow water)
    {
        var way = WayOf(grid.WorldSideOf(water.Entry)) * ((Edge - MathF.Min(water.Fill * 2f * Edge, Edge)) / 16f);
        return new Vector3(way.X, 0f, way.Y);
    }

    /// <summary>The direction, over the ground, of a side of the world.</summary>
    internal static Vector2 WayOf(int worldSide) => (worldSide & 3) switch
    {
        0 => Vector2.UnitX,
        1 => Vector2.UnitY,
        2 => -Vector2.UnitX,
        _ => -Vector2.UnitY,
    };

    private static float HeightAt(float level) => Bed + (Surface - Bed) * level;

    // How high the water stands in what a tile is fed from by the side
    private static float LevelBefore(LiveRootChannels live, int tile, int side) =>
        live.Grid.TryNeighbor(tile, side, out var before) ? live.Flow[before].Level : 1f;

    // Whether the groove goes on past the tile's edge with no water in it, so that the end of this water shows
    private static bool GoesOnDry(LiveRootChannels live, int tile, int side)
    {
        var (grid, flow) = (live.Grid, live.Flow);
        if (flow.IsTurning(tile)) return true;
        if (side == ChannelGrid.Back && tile == grid.SpringColumn) return false;
        if (side == ChannelGrid.Ahead && tile == grid.LastTile) return flow.Basin <= 0f;
        if (!grid.TryNeighbor(tile, side, out var next)) return false;
        return flow.IsTurning(next) || (flow[next].Fill <= 0f && grid.Opens(next, flow.Turns[next], side + ChannelGrid.Back));
    }

    // A strip of the surface along a groove, between two distances from the middle; its water runs outward, or inward with a
    // flow less than none
    private void Top(int worldSide, float from, float fromHeight, float to, float toHeight, float flow)
    {
        var code = Vertex.EncodeWaterFlow(WayOf(worldSide) * flow, falling: false);
        Quad(Vector3.UnitY, code, At(worldSide, from, -HalfWidth, fromHeight), At(worldSide, to, -HalfWidth, toHeight),
            At(worldSide, to, HalfWidth, toHeight), At(worldSide, from, HalfWidth, fromHeight));
    }

    // The end of the water across a groove, looking out along the side or, with -1, back in
    private void Face(int worldSide, float at, float height, float outward)
    {
        var way = WayOf(worldSide) * outward;
        Quad(new Vector3(way.X, 0f, way.Y), Vertex.EncodeWaterFlow(way * RunningFlow, falling: true),
            At(worldSide, at, -HalfWidth, Bed), At(worldSide, at, -HalfWidth, height),
            At(worldSide, at, HalfWidth, height), At(worldSide, at, HalfWidth, Bed));
    }

    // A level piece of the surface, by its corners from the middle of the cell
    private void Sheet(float x0, float z0, float x1, float z1, float height, Vector2 flow) =>
        Quad(Vector3.UnitY, Vertex.EncodeWaterFlow(flow, falling: false), Turned(x0, z0, height), Turned(x0, z1, height),
            Turned(x1, z1, height), Turned(x1, z0, height));

    private Vector3 At(int worldSide, float along, float across, float height)
    {
        var way = WayOf(worldSide);
        return Turned(way.X * along - way.Y * across, way.Y * along + way.X * across, height);
    }

    private Vector3 Turned(float x, float z, float height) =>
        new(0.5f + (x * _cos - z * _sin) / 16f, MathF.Round(height / 16f * HeightSteps), 0.5f + (x * _sin + z * _cos) / 16f);

    private void Quad(Vector3 normal, ushort flow, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var first = (uint)Vertices.Count;
        Span<Vector2> uvs = stackalloc Vector2[4];
        Still.CornersTo(uvs);
        ReadOnlySpan<Vector3> corners = [a, b, c, d];
        for (var i = 0; i < corners.Length; i++)
            Vertices.Add(new Vertex(corners[i], 255, 255, 255, WaterAlpha, uvs[i], _layer, normal: normal, waterSurface: flow));
        Indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    private void Close(int first, Vector3 origin) => Patches.Add(new Patch(origin, first, Indices.Count - first));
}
