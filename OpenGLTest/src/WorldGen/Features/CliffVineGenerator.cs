using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Dynamic-only greenery on steep cliff faces: a strand of <c>cliff_vine</c>, a flat vine attached to the
/// rock behind it, hanging from the top of a face in the forest, jungle and taiga. A face is where a
/// column's ground lies at least <see cref="GroundCoverConfig.CliffVineMinDrop"/> cells under a horizontal
/// neighbor's; the strand fills the low column's air beside the wall from the neighbor's top cell down,
/// its presence and length hashed from (column, direction), so every chunk of a face decides its own
/// cells alike. The vine's state byte is its facing (away from the wall), which also names the wall
/// cell holding it up. Never written into anything but air.
/// </summary>
internal static class CliffVineGenerator
{
    private const int StrandSalt = 0x0C11FF;

    private static readonly ushort Vine = ContentRegistry.RequireBlock("cliff_vine").Id;

    // The four walls a strand may hang on, in the fixed order a corner cell tries them: the step to the
    // wall and the facing the vine takes (the outward normal of the wall face, see HorizontalFacing)
    private static readonly (int Dx, int Dz, byte Facing)[] Walls = [(1, 0, 2), (-1, 0, 3), (0, 1, 0), (0, -1, 1)];

    /// <summary>
    /// The strand on the face behind column (x, z) toward wall <paramref name="wall"/> (an index into the
    /// wall table) for a ground at <paramref name="ground"/> under a wall top at <paramref name="top"/>:
    /// how many cells it hangs down from the top, or 0 for none.
    /// </summary>
    internal static int StrandLength(int x, int z, int wall, int ground, int top)
    {
        var drop = top - ground;
        if (drop < GroundCoverConfig.CliffVineMinDrop) return 0;
        var h = SplitMix64.Hash(x * 4 + wall, z, WorldGenerationConfig.Seed ^ StrandSalt);
        if (SplitMix64.Unit(h, 0) >= GroundCoverConfig.CliffVineChance) return 0;
        var span = GroundCoverConfig.CliffVineMaxLength - GroundCoverConfig.CliffVineMinLength + 1;
        var length = GroundCoverConfig.CliffVineMinLength + (int)(SplitMix64.Unit(h, 1) * span);
        // Never past the foot: the lowest vine cell sits on or above the ground's air cell
        return System.Math.Min(length, drop);
    }

    /// <summary>Stamps the strands of every cliff face beside this chunk's columns into its air.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0,
        int worldZ0)
    {
        var cx = worldX0 >> Chunk.SizeShift;
        var cz = worldZ0 >> Chunk.SizeShift;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            if (column.Biomes[ci] is not (Biome.Forest or Biome.Jungle or Biome.Taiga)) continue;
            var ground = column.Heights[ci];
            // Every strand cell lies above the ground, so a ground at this chunk's top leaves none here
            if (ground >= worldY0 + Chunk.Size - 1) continue;
            for (var w = 0; w < Walls.Length; w++)
            {
                var (dx, dz, facing) = Walls[w];
                var nx = x + dx;
                var nz = z + dz;
                var inside = (uint)nx < Chunk.Size && (uint)nz < Chunk.Size;
                var wallColumn = inside
                    ? column
                    : ColumnCache.Get(cx + (nx >> Chunk.SizeShift), cz + (nz >> Chunk.SizeShift));
                var wallIndex = ((nx & Chunk.Size - 1) << Chunk.SizeShift) | (nz & Chunk.Size - 1);
                // The bare walls of the alpine land grow none
                if (wallColumn.Alpine?[wallIndex] is > CraggySurface.Land) continue;
                var top = wallColumn.Heights[wallIndex];
                var length = StrandLength(worldX0 + x, worldZ0 + z, w, ground, top);
                if (length == 0) continue;
                if (HangStrand(blocks, ref state, x, z, nx, nz, inside, wallColumn, wallIndex, top, length, worldY0,
                        facing)) break;
            }
        }
    }

    /// <summary>Writes one strand's cells that fall inside this chunk; whether any was written, so a corner
    /// cell keeps the first wall that holds it.</summary>
    private static bool HangStrand(ushort[] blocks, ref byte[]? state, int x, int z, int nx, int nz, bool inside,
        ColumnData wallColumn, int wallIndex, int top, int length, int worldY0, byte facing)
    {
        var wrote = false;
        for (var y = top; y > top - length; y--)
        {
            var ly = y - worldY0;
            if ((uint)ly >= Chunk.Size) continue;
            var i = Chunk.Idx(x, ly, z);
            if (blocks[i] != BlockType.Air) continue;
            // A wall cell in this chunk must really hold a full face (a cave or a tree may have opened it);
            // across the chunk border the column fill's solid stands in for it, which is the heightmap except
            // in a funky column's hollows (an overhang's underside holds nothing)
            if (inside ? !BlockType.HoldsFullFace(blocks[Chunk.Idx(nx, ly, nz)], 0)
                    : !wallColumn.IsFilledSolid(wallIndex, y)) continue;
            blocks[i] = Vine;
            (state ??= new byte[Chunk.BlockCount])[i] = facing;
            wrote = true;
        }
        return wrote;
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: from the lowest ground's air cell up to the
    /// tallest wall top, a neighbor column's ground, which the neighborhood maximum bounds.</summary>
    internal static StampBand WriteBand(ColumnData column, int neighborhoodMax) =>
        new(column.MinHeight + 1, neighborhoodMax);
}
