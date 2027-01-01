using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// The sulfur of the volcanic ground (tuning <see cref="MineralConfig"/>; a hot spring's floor is
/// <c>HotSpringGenerator</c>'s own):
/// <list type="bullet">
/// <item><b>The scorchlands</b>: a 2D patch noise over Charred land turns a dry column's top cell, on gentle ground or by lava, to
/// <c>sulfur_block</c> (a crust) and, where it runs higher, heaps a mound of one or two cells over it. Both thresholds fall
/// on a column a few columns from a lava pool (<see cref="ColumnData.LavaPool"/>), so the sulfur gathers by the lava and
/// vents. A pure function of the column and the seed; every chunk of the column writes its own share.</item>
/// <item><b>Hell</b>: small pockets on the cave faces of its rock (hellrock, scorched hellrock, basalt), a fine 3D
/// lattice turning the face cells of a pocket to sulfur, more of them near a layer's lava
/// (<see cref="HellGenerator.RowsAboveLava"/>).</item>
/// </list>
/// Dynamic worlds only. Writes only the chunk's own cells.
/// </summary>
public static class SulfurDeposits
{
    private const int HellSalt = 0x5F20;

    private static FastNoiseLite PatchNoise;

    /// <summary>The block both deposits are made of.</summary>
    public static readonly ushort Sulfur;

    private static readonly ushort[] HellHosts;

    static SulfurDeposits()
    {
        Reseed();
        Sulfur = ContentRegistry.RequireBlock("sulfur_block").Id;
        HellHosts = Array.ConvertAll(["hellrock", "scorched_hellrock", "basalt"],
            static name => ContentRegistry.RequireBlock(name).Id);
    }

    /// <summary>Builds the noise from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    // The lava rim's own crust roll
    private const int LavaRimSalt = 0x5F21;

    internal static void Reseed() => PatchNoise = TerrainGenerator.MakeNoise(225, MineralConfig.SulfurPatchFrequency);

    /// <summary>
    /// How many cells of sulfur a Charred column (x, z) wears at its top: 0 bare, 1 a crust (its top cell), 2 or 3 a
    /// mound (the crust and one or two cells heaped over it). <paramref name="nearLava"/> lowers the thresholds, and a
    /// lava rim's column outside every patch still crusts by its own roll, so each lava pool's vents gather sulfur
    /// wherever the patch noise lies low.
    /// </summary>
    public static int ScorchCellsAt(int x, int z, bool nearLava)
    {
        var shift = nearLava ? MineralConfig.SulfurLavaShift : 0f;
        var patch = PatchNoise.GetNoise(x, z);
        if (patch <= MineralConfig.SulfurCrustThreshold - shift)
            return nearLava && SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ LavaRimSalt), 0)
                < MineralConfig.SulfurLavaRimChance ? 1 : 0;
        var mound = MineralConfig.SulfurMoundThreshold - shift;
        if (patch <= mound) return 1;
        // The mound's height climbs over its threshold toward the patch's core
        return patch > mound + (1f - mound) * 0.5f ? 3 : 2;
    }

    /// <summary>Every world y the scorch stamp can write in a chunk over <paramref name="column"/>: the column tops and
    /// the mounds two cells over them.</summary>
    internal static StampBand ScorchWriteBand(ColumnData column) => new(column.MinHeight, column.MaxHeight + 2);

    /// <summary>Stamps the scorchlands' crusts and mounds into the chunk at world origin (worldX0, worldY0, worldZ0):
    /// a Charred column with no water or lava over it, its top cell solid; a mound cell goes only into air.</summary>
    internal static void StampScorch(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        var volcano = VolcanoStamp.DungeonOver(worldX0, worldY0, worldZ0);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            if (column.Biomes[i] != Biome.Charred || column.WaterLevel[i] != TerrainGenerator.NoWater) continue;
            var height = column.Heights[i];
            if (height + 2 < worldY0 || height >= worldY0 + Chunk.Size) continue;
            // Only gentle ground, or a lava lake's rim however steep (where the vents crust it): a crust on a spire's
            // or a cliff's top would cap it like paint
            var nearLava = NearLava(column, x, z);
            if (!nearLava && !Gentle(column, x, z, height)) continue;
            int wx = worldX0 + x, wz = worldZ0 + z;
            var cells = ScorchCellsAt(wx, wz, nearLava);
            if (cells == 0) continue;
            if (volcano.Exists && VolcanoShape.InDeepBox(volcano, wx, height, wz, wx, height + cells, wz)) continue;
            for (var d = 0; d < cells; d++)
            {
                var ly = height + d - worldY0;
                if ((uint)ly >= Chunk.Size) continue;
                var idx = Chunk.Idx(x, ly, z);
                // The crust takes the top cell only where it is solid ground; a mound cell only the air over it
                if (d == 0 ? BlockType.IsSolid(blocks[idx]) && !BlockType.IsFluid(blocks[idx]) : blocks[idx] == BlockType.Air)
                    blocks[idx] = Sulfur;
                else if (d == 0) break;
            }
        }
    }

    // Whether no in-chunk face neighbor's top stands more than two blocks from the column's (a spire's or a cliff's
    // face drops further), a lava or water neighbor
    // aside (its drop is a shore, where the sulfur gathers, not a cliff); the column data is the same for every chunk of
    // the column, so the answer is too
    private static bool Gentle(ColumnData column, int x, int z, int height)
    {
        return Near(x - 1, z) && Near(x + 1, z) && Near(x, z - 1) && Near(x, z + 1);

        bool Near(int nx, int nz)
        {
            if ((uint)nx >= Chunk.Size || (uint)nz >= Chunk.Size) return true;
            var n = (nx << Chunk.SizeShift) | nz;
            return column.LavaPool[n] || column.WaterLevel[n] != TerrainGenerator.NoWater
                   || Math.Abs(column.Heights[n] - height) <= 2;
        }
    }

    // Whether a lava pool column lies within the reach of column (x, z) inside this chunk column (the column data is
    // the same for every chunk of it, so the answer is too)
    private static bool NearLava(ColumnData column, int x, int z)
    {
        const int reach = MineralConfig.SulfurLavaReach;
        for (var dx = Math.Max(0, x - reach); dx <= Math.Min(Chunk.SizeMask, x + reach); dx++)
        for (var dz = Math.Max(0, z - reach); dz <= Math.Min(Chunk.SizeMask, z + reach); dz++)
            if (column.LavaPool[(dx << Chunk.SizeShift) | dz])
                return true;
        return false;
    }

    /// <summary>Whether a hell rock face cell at world (x, y, z) lies in a sulfur pocket.</summary>
    public static bool InHellPocket(int x, int y, int z)
    {
        var rows = HellGenerator.RowsAboveLava(y);
        var lava = rows < 0 ? 0f : Math.Max(0f, 1f - (float)rows / WorldGenerationConfig.VulcaniteLavaReachBlocks);
        var from = MineralConfig.HellSulfurFrom - MineralConfig.HellSulfurLavaShift * lava;
        var value = ValueLattice.Sample(x + 0.5f, y + 0.5f, z + 0.5f, MineralConfig.HellSulfurSpacing, HellSalt);
        return value >= from && (value >= MineralConfig.HellSulfurFull - MineralConfig.HellSulfurLavaShift * lava
                                 || SplitMix64.Unit(HellBiomes.Hash(x, y, z, (ulong)HellSalt), 0) < (value - from) * 16f);
    }

    /// <summary>Stamps hell's sulfur pockets into the chunk at world origin (worldX0, worldY0, worldZ0): a cell of hell
    /// rock with an in-chunk air face neighbor, in a pocket, becomes sulfur (a sulfur cell is no air, so the rock behind it
    /// never becomes a face and a pocket stays one cell deep).</summary>
    internal static void StampHell(ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        var top = Math.Min(Chunk.SizeMask, WorldGenerationConfig.HellTopY - worldY0);
        for (var y = top; y >= 0; y--)
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var idx = Chunk.Idx(x, y, z);
            if (Array.IndexOf(HellHosts, blocks[idx]) < 0 || !FacesAir(blocks, x, y, z)) continue;
            if (InHellPocket(worldX0 + x, worldY0 + y, worldZ0 + z))
                blocks[idx] = Sulfur;
        }
    }

    /// <summary>Every world y the hell stamp can write: hell.</summary>
    internal static StampBand HellWriteBand() => HellGenerator.WriteBand();

    // Whether an in-chunk face neighbor is air (a sulfur cell is not, so a pocket never eats inward past its face)
    private static bool FacesAir(ushort[] blocks, int x, int y, int z) =>
        (x > 0 && blocks[Chunk.Idx(x - 1, y, z)] == BlockType.Air) || (x < Chunk.SizeMask && blocks[Chunk.Idx(x + 1, y, z)] == BlockType.Air)
        || (y > 0 && blocks[Chunk.Idx(x, y - 1, z)] == BlockType.Air) || (y < Chunk.SizeMask && blocks[Chunk.Idx(x, y + 1, z)] == BlockType.Air)
        || (z > 0 && blocks[Chunk.Idx(x, y, z - 1)] == BlockType.Air) || (z < Chunk.SizeMask && blocks[Chunk.Idx(x, y, z + 1)] == BlockType.Air);
}
