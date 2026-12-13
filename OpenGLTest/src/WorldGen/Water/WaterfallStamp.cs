using System;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Writes a chunk's share of the waterfalls of <see cref="WaterfallSites"/> (and of the spire falls, <see cref="SpireFalls"/>,
/// and the river steps' falls, <see cref="RiverFalls"/>), late in the fill so no surface feature
/// writes over them: each lane's spring (a source one block under the cliff top, on a stone sill), the lip in front of
/// it (flowing level 1) and the column falling from the lip to the water at the cliff foot (falling cells). That is
/// exactly the state the fluid simulation settles a source in that spot into (<see cref="FluidState"/>: the lip is one
/// level thinner than the spring and every cell under fluid falls), so the fall looks continuous as soon as the chunk
/// loads and the simulation has nothing to do: the cells sit above their columns' heights, which the fluid wake never
/// schedules, and a player's edit beside them wakes them like any other water. The cells under, over, beside and
/// behind each spring are made stone wherever they are open, so a cave cutting through the cliff never gives a spring
/// a second outlet, and every cell its box and the column round it leave open at or under the water's level (a cave or
/// a cave entrance breaking out beside the pool) is made stone, so the pool and the slot never drain into one. A fall
/// whose box meets a surface structure
/// (which would overwrite part of it later) is left out whole.
/// </summary>
internal static class WaterfallStamp
{
    /// <summary>The world-y band the waterfalls reaching the chunk column at (<paramref name="worldX0"/>,
    /// <paramref name="worldZ0"/>) write: the cliff falls' (<see cref="WaterfallSites"/>) and the spire falls'
    /// (<see cref="SpireFalls"/>).</summary>
    internal static StampBand WriteBand(int worldX0, int worldZ0)
    {
        var cliffs = WaterfallSites.WriteBand(worldX0, worldZ0);
        var spires = SpireFalls.WriteBand(worldX0, worldZ0);
        var rivers = RiverFalls.WriteBand(worldX0, worldZ0);
        return new StampBand(Math.Min(cliffs.Min, Math.Min(spires.Min, rivers.Min)),
            Math.Max(cliffs.Max, Math.Max(spires.Max, rivers.Max)));
    }

    /// <summary>Writes the cells of every waterfall reaching this chunk (pure per chunk: each chunk writes only its own
    /// cells of a site every chunk derives the same way).</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var wx = worldX0 + x;
            var wz = worldZ0 + z;
            if (!WaterfallSites.TryGetAt(wx, wz, out var site) && !SpireFalls.TryGetAt(wx, wz, out site)
                && !RiverFalls.TryGetAt(wx, wz, out site))
                continue;
            var (minX, minZ, maxX, maxZ) = site.Box;
            if (SurfaceStructureFootprints.Meets(minX, minZ, maxX, maxZ)) continue;

            var along = site.Along(wx, wz);
            var across = site.Across(wx, wz);
            var lane = across >= 0 && across < site.Width;
            if (along == 0 && lane)
            {
                Write(blocks, ref state, x, site.SpringY, z, worldY0, TerrainGenerator.SeaBlock, FluidState.Source);
                Sill(blocks, ref state, x, site.SpringY - 1, z, worldY0);
                Sill(blocks, ref state, x, site.SpringY + 1, z, worldY0);
            }
            else if (along == 1 && lane)
            {
                Write(blocks, ref state, x, site.SpringY, z, worldY0, TerrainGenerator.SeaBlock, FluidState.Flowing(1));
                for (var y = site.Level + 1; y < site.SpringY; y++)
                    Write(blocks, ref state, x, y, z, worldY0, TerrainGenerator.SeaBlock, FluidState.Falling);
            }
            else if (along <= 0 && across >= -1 && across <= site.Width)
            {
                for (var y = site.SpringY - 1; y <= site.SpringY + 1; y++) Sill(blocks, ref state, x, y, z, worldY0);
            }
        }

        var last = Chunk.Size - 1;
        foreach (var site in WaterfallSites.SitesMeeting(worldX0 - 1, worldZ0 - 1, worldX0 + last + 1, worldZ0 + last + 1))
            PlugBasin(blocks, ref state, site, worldX0, worldY0, worldZ0);
        foreach (var site in SpireFalls.FallsMeeting(worldX0 - 1, worldZ0 - 1, worldX0 + last + 1, worldZ0 + last + 1))
            PlugBasin(blocks, ref state, site, worldX0, worldY0, worldZ0);
        foreach (var site in RiverFalls.SitesMeeting(worldX0 - 1, worldZ0 - 1, worldX0 + last + 1, worldZ0 + last + 1))
            PlugBasin(blocks, ref state, site, worldX0, worldY0, worldZ0);
    }

    // Water has filled every wet column's open cells by now, so air at or under the level in the box or the column round
    // it is a dry column's cave or cave entrance beside the pool: it becomes stone, so the water has nowhere to go
    private static void PlugBasin(ushort[] blocks, ref byte[]? state, WaterfallSite site, int worldX0, int worldY0,
        int worldZ0)
    {
        var (minX, minZ, maxX, maxZ) = site.Box;
        if (SurfaceStructureFootprints.Meets(minX, minZ, maxX, maxZ)) return;
        var fromX = Math.Max(minX - 1, worldX0);
        var toX = Math.Min(maxX + 1, worldX0 + Chunk.Size - 1);
        var fromZ = Math.Max(minZ - 1, worldZ0);
        var toZ = Math.Min(maxZ + 1, worldZ0 + Chunk.Size - 1);
        var fromY = Math.Max(site.Level - BigWaterConfig.WaterfallSlotDepth, worldY0);
        var toY = Math.Min(site.Level, worldY0 + Chunk.Size - 1);
        for (var wx = fromX; wx <= toX; wx++)
        for (var wz = fromZ; wz <= toZ; wz++)
        for (var y = fromY; y <= toY; y++)
        {
            var i = Chunk.Idx(wx - worldX0, y - worldY0, wz - worldZ0);
            if (blocks[i] == BlockType.Air) Write(blocks, ref state, wx - worldX0, y, wz - worldZ0, worldY0, TerrainGenerator.RockBlock, 0);
        }
    }

    // A cell the spring rests on or beside must hold: anything open there (a cave, a plant, a fluid) becomes stone
    private static void Sill(ushort[] blocks, ref byte[]? state, int x, int y, int z, int worldY0)
    {
        var ly = y - worldY0;
        if (ly is < 0 or >= Chunk.Size) return;
        var id = blocks[Chunk.Idx(x, ly, z)];
        if (BlockType.IsSolid(id) && !BlockType.IsFluid(id)) return;
        Write(blocks, ref state, x, y, z, worldY0, TerrainGenerator.RockBlock, 0);
    }

    private static void Write(ushort[] blocks, ref byte[]? state, int x, int y, int z, int worldY0, ushort id, byte value)
    {
        var ly = y - worldY0;
        if (ly is < 0 or >= Chunk.Size) return;
        var i = Chunk.Idx(x, ly, z);
        blocks[i] = id;
        if (value != 0) (state ??= new byte[Chunk.BlockCount])[i] = value;
        else if (state is not null) state[i] = 0;
    }
}
