using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Fossils;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// Digs and dresses a chunk's share of the underground jungle after every natural stamp: opens each column's run, lays
/// its ground and water, grows its plants, skins the rock round it, half buries its fossils and roots its trees. The caves that meet it stay open
/// into it, but no fluid does: a fluid cell beside the opening turns to stone, the ground and banks under and beside the
/// land's own water are always whole, and falling water is written as the fluid simulation would settle it, so nothing
/// moves when the chunk loads.
/// </summary>
internal static class UnderJungleStamp
{
    /// <summary>How many cells of ground the land lays under its floor, and of rock it may touch over its roof.</summary>
    internal const int GroundDepth = 4;
    internal const int RoofDepth = 2;

    /// <summary>The rows the land can write, anywhere.</summary>
    internal static StampBand WriteBand() =>
        new(UnderJungleField.LowestY - GroundDepth, UnderJungleConfig.RoofLimitY + 2 * RoofDepth);

    internal static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        var land = LandChunk.Get(worldX0 >> Chunk.SizeShift, worldZ0 >> Chunk.SizeShift);
        if (!land.AnyOpen) return;
        var pit = UnderJungleMires.InColumn(worldX0 >> Chunk.SizeShift, worldZ0 >> Chunk.SizeShift);
        var y0 = Math.Max(worldY0, land.MinY);
        var y1 = Math.Min(worldY0 + Chunk.SizeMask, land.MaxY);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var column = land[x, z];
            var mire = pit?.DepthAt(x, z) ?? 0;
            LandColumn west = land[x - 1, z], east = land[x + 1, z], north = land[x, z - 1], south = land[x, z + 1];
            if (!column.IsOpen && !west.IsOpen && !east.IsOpen && !north.IsOpen && !south.IsOpen) continue;
            for (var y = y0; y <= y1; y++)
            {
                var i = Chunk.Idx(x, y - worldY0, z);
                byte flow = 0;
                ushort id;
                if (column.Opens(y) || column.Spring != LandColumn.None && y >= column.Floor && y <= column.Spring)
                    id = OpenCell(column, mire > 0, worldX0 + x, y, worldZ0 + z, out flow);
                else if (column.IsOpen && y < column.Floor && y >= column.Floor - GroundDepth)
                {
                    if (column.Burrowed && blocks[i] == BlockType.Air) continue;
                    var under = column.Floor - 1 - y;
                    id = under < mire ? UnderJungleMires.BlockOf(pit!)
                        : under == 0 && pit?.IsRim(x, z) == true ? UnderJungleGround.Mud
                        : UnderJungleGround.GroundAt(column, worldX0 + x, worldZ0 + z, under);
                }
                else
                {
                    id = RockCell(blocks[i], column, west, east, north, south, worldX0 + x, y, worldZ0 + z);
                    if (id == blocks[i]) continue;
                }

                blocks[i] = id;
                if (flow != 0) (state ??= new byte[Chunk.BlockCount])[i] = flow;
                else if (state != null) state[i] = 0;
            }
        }
        FossilSites.StampJungle(blocks, state, worldX0, worldY0, worldZ0);
        UnderJungleTrees.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
    }

    // A cell of the opening: still water, falling water, a plant, a hanging plant or air
    private static ushort OpenCell(in LandColumn column, bool overMire, int x, int y, int z, out byte flow)
    {
        flow = 0;
        if (y <= column.WaterTop || y == column.Spring) return UnderJungleGround.Water;
        if (y < column.Spring || y < column.FallTop)
        {
            flow = FluidState.Falling;
            return UnderJungleGround.Water;
        }
        if (y == column.FallTop)
        {
            flow = FluidState.Flowing(1);
            return UnderJungleGround.Water;
        }
        if (!column.HasWater && !overMire && UnderJungleGround.PlantAt(column, x, z, y - column.Floor) is var plant && plant != BlockType.Air)
            return plant;
        return UnderJungleGround.HangingAt(column, x, z, column.Roof - y);
    }

    // A cell round the opening: kept as it was unless the land touches it. Rock takes the land's skin; a fluid, or a hole
    // the land's own water would run out of or a hanging plant needs, is closed; a plant the digging cut loose goes
    private static ushort RockCell(ushort was, in LandColumn column, in LandColumn west, in LandColumn east,
        in LandColumn north, in LandColumn south, int x, int y, int z)
    {
        if (IsBesideSpring(column, y) || IsBesideSpring(west, y) || IsBesideSpring(east, y) || IsBesideSpring(north, y)
            || IsBesideSpring(south, y))
            return UnderJungleGround.Stone;
        var over = column.IsOpen && y == column.Roof + 1;
        if (!over && !west.Opens(y) && !east.Opens(y) && !north.Opens(y) && !south.Opens(y)) return was;

        if (BlockType.IsFluid(was)) return UnderJungleGround.Overgrown;
        if (was == BlockType.Air || !BlockType.IsSolid(was))
        {
            if (over && UnderJungleGround.HangingAt(column, x, z, 0) != BlockType.Air) return UnderJungleGround.Overgrown;
            return HoldsWater(west, y) || HoldsWater(east, y) || HoldsWater(north, y) || HoldsWater(south, y)
                ? UnderJungleGround.Overgrown
                : BlockType.Air;
        }
        return was == UnderJungleGround.Stone ? UnderJungleGround.WallAt(x, y, z) : was;
    }

    private static bool IsBesideSpring(in LandColumn column, int y) =>
        column.Spring != LandColumn.None && (y == column.Spring || y == column.Spring + 1);

    private static bool HoldsWater(in LandColumn column, int y) =>
        column.IsOpen && y >= column.Floor && (y <= column.WaterTop || y <= column.FallTop);
}
