using System;
using System.Collections.Generic;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Support;

/// <summary>Sets down a whole water wheel, hub and rim, by a test's raw cell writer.</summary>
internal static class TestWheels
{
    internal delegate void SetCell(int x, int y, int z, ushort id, byte state);

    private static BlockType Hub => ContentRegistry.RequireBlock("water_wheel");

    /// <summary>Writes the wheel with its hub in <paramref name="hub"/>, turned as <paramref name="state"/> says, one of its
    /// rim cells holding still water when <paramref name="inWater"/>. Returns the rim's cells and their own states.</summary>
    internal static List<((int X, int Y, int Z) Cell, byte Own)> Raise(SetCell set, (int X, int Y, int Z) hub, byte state,
        bool inWater)
    {
        set(hub.X, hub.Y, hub.Z, Hub.Id, state);
        List<((int X, int Y, int Z) Cell, byte Own)> rim = [.. WheelShape.RimOf(hub, WheelShape.AxisOf(Hub.Id, state))];
        foreach (var (cell, own) in rim) Fill(set, cell, own, null);
        if (inWater) Fill(set, rim[0].Cell, rim[0].Own, FluidState.Source);
        return rim;
    }

    /// <summary><see cref="Raise(SetCell, ValueTuple{int, int, int}, byte, bool)"/> in the chunk at the origin.</summary>
    internal static List<((int X, int Y, int Z) Cell, byte Own)> Raise(Chunk chunk, (int X, int Y, int Z) hub, byte state,
        bool inWater) =>
        Raise((x, y, z, id, s) => chunk.SetBlockRaw(x, y, z, id, s), hub, state, inWater);

    internal static void Fill(Chunk chunk, (int X, int Y, int Z) cell, byte own, byte? level) =>
        Fill((x, y, z, id, s) => chunk.SetBlockRaw(x, y, z, id, s), cell, own, level);

    /// <summary>Writes one rim cell, holding water at <paramref name="level"/>, or dry for null.</summary>
    internal static void Fill(SetCell set, (int X, int Y, int Z) cell, byte own, byte? level)
    {
        var id = Hub.WheelRimId;
        if (level is { } water)
            Assert.True(FloodedBlocks.TryFill(ref id, ref own, ContentRegistry.RequireBlock("water").Id, water));
        set(cell.X, cell.Y, cell.Z, id, own);
    }
}
