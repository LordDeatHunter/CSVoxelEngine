using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// The black-powder minerals of the overworld's caves (tuning <see cref="MineralConfig"/>), one pass over a chunk after
/// the cave dressing, every decision a hash or lattice value of the cell and the seed read against the chunk's own cells
/// (a neighbor outside the chunk counts as closed, like <see cref="CaveDressing"/>):
/// <list type="bullet">
/// <item><b>Saltpeter</b> under the dry biomes (<see cref="IsDry"/>: the desert, the steppe and the savanna): a cave
/// face of plain rock (stone, the sandstones, limestone) that a 3D lattice puts in a patch becomes
/// <c>saltpeter_crust</c>, on walls, floors and ceilings alike. The lattice leaves most of the caves bare; a patch is
/// several blocks wide and its edge frays, each cell near it rolling against how deep in the patch it lies.</item>
/// <item><b>Magnetite</b> in the deep caves (<see cref="MineralConfig.MagnetiteMinDepth"/> under the column's top and
/// more): on the floors of a batch, a coarser lattice, piles of <see cref="MineralConfig.MagnetiteMinStones"/> to the
/// pile's <c>stackMax</c> magnetite pebbles, the count written to the state byte (the pile's own meaning of it).</item>
/// </list>
/// Dynamic worlds only (a Legacy world generates exactly what it did). Writes only the chunk's own cells.
/// </summary>
public static class CaveMinerals
{
    private const int SaltpeterSalt = 0x5A17;
    private const ulong SaltpeterEdgeSalt = 0x5A18UL;
    private const int MagnetiteSalt = 0x3A67;
    private const ulong MagnetitePileSalt = 0x3A68UL;

    /// <summary>The saltpeter crust block.</summary>
    public static readonly ushort Saltpeter = ContentRegistry.RequireBlock("saltpeter_crust").Id;

    /// <summary>The magnetite pebble pile.</summary>
    public static readonly ushort Magnetite = ContentRegistry.RequireBlock("magnetite_pebble_pile").Id;

    private static readonly int MagnetiteMaxStones = Math.Max(MineralConfig.MagnetiteMinStones,
        (int)BlockType.ById[Magnetite]!.StackMax);

    // The plain rocks of a cave face the crust takes over
    private static readonly ushort[] Hosts = Array.ConvertAll(
        ["stone", "sandstone", "red_sandstone", "orange_sandstone", "cream_sandstone", "dark_red_sandstone", "limestone"],
        static name => ContentRegistry.RequireBlock(name).Id);

    /// <summary>Whether the caves under a column of <paramref name="biome"/> wear saltpeter: the dry biomes.</summary>
    public static bool IsDry(Biome biome) => biome is Biome.Desert or Biome.Steppe or Biome.Savanna;

    /// <summary>Every world y the pass can write: above the barrier, under the column tops.</summary>
    internal static StampBand WriteBand(ColumnData column) => new(WorldGenerationConfig.BarrierTopY + 1, column.MaxHeight);

    /// <summary>How deep world cell (x, y, z) lies in a saltpeter patch, 0..1 (0 through most of the caves).</summary>
    public static float SaltpeterPatchAt(int x, int y, int z) =>
        Ramp(ValueLattice.Sample(x + 0.5f, y + 0.5f, z + 0.5f, MineralConfig.SaltpeterPatchSpacing, SaltpeterSalt),
            MineralConfig.SaltpeterPatchFrom, MineralConfig.SaltpeterPatchFull);

    /// <summary>The share of deep cave floors holding a magnetite pile round world cell (x, y, z).</summary>
    public static float MagnetiteChanceAt(int x, int y, int z) =>
        MineralConfig.MagnetitePileChance
        * Ramp(ValueLattice.Sample(x + 0.5f, y + 0.5f, z + 0.5f, MineralConfig.MagnetiteClusterSpacing, MagnetiteSalt),
            MineralConfig.MagnetiteClusterFrom, MineralConfig.MagnetiteClusterFull);

    /// <summary>Stamps the chunk at world origin (worldX0, worldY0, worldZ0); <paramref name="state"/> is its state array,
    /// allocated at the first pile.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        var bottom = Math.Max(0, WorldGenerationConfig.BarrierTopY + 1 - worldY0);
        // A volcano's dungeon owns its box
        var volcano = VolcanoStamp.DungeonOver(worldX0, worldY0, worldZ0);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var top = Math.Min(Chunk.SizeMask, column.UndergroundTop(ci) - 1 - worldY0);
            if (top < bottom) continue;
            var dry = IsDry(column.Biomes[ci]);
            var height = column.Heights[ci];
            int wx = worldX0 + x, wz = worldZ0 + z;
            for (var y = top; y >= bottom; y--)
            {
                var wy = worldY0 + y;
                var depth = height - wy;
                if (volcano.Exists && VolcanoShape.InDeepBox(volcano, wx, wy, wz, wx, wy, wz)) continue;
                var idx = Chunk.Idx(x, y, z);
                var id = blocks[idx];
                if (dry && MineralConfig.SaltpeterEnabled && depth >= MineralConfig.SaltpeterMinDepth && Array.IndexOf(Hosts, id) >= 0
                    && FacesCave(blocks, column, x, y, z, wy) && InSaltpeter(wx, wy, wz))
                    blocks[idx] = Saltpeter;
                else if (MineralConfig.MagnetiteEnabled && id == BlockType.Air && depth >= MineralConfig.MagnetiteMinDepth && y > 0)
                    TryMagnetite(blocks, ref state, x, y, z, wx, wy, wz);
            }
        }
    }

    /// <summary>Whether a cave-face cell at world (x, y, z) is crusted: deep in a patch it always is, and toward the
    /// patch's edge each cell rolls against its depth, so the edge frays instead of following the lattice's curve.</summary>
    public static bool InSaltpeter(int x, int y, int z)
    {
        var patch = SaltpeterPatchAt(x, y, z);
        if (patch <= 0f) return false;
        return patch >= 1f || SplitMix64.Unit(HellBiomes.Hash(x, y, z, SaltpeterEdgeSalt), 0) < patch;
    }

    // A floor air cell of the deep caves, in a batch: a pile of magnetite pebbles, its stone count in the state byte
    private static void TryMagnetite(ushort[] blocks, ref byte[]? state, int x, int y, int z, int wx, int wy, int wz)
    {
        var below = blocks[Chunk.Idx(x, y - 1, z)];
        if (!BlockType.IsSolid(below) || !BlockType.Occludes(below) || BlockType.IsTreeWood(below)) return;
        var chance = MagnetiteChanceAt(wx, wy, wz);
        if (chance <= 0f) return;
        var hash = HellBiomes.Hash(wx, wy, wz, MagnetitePileSalt);
        if (SplitMix64.Unit(hash, 0) >= chance) return;
        var span = MagnetiteMaxStones - MineralConfig.MagnetiteMinStones + 1;
        var stones = MineralConfig.MagnetiteMinStones + (int)(SplitMix64.Unit(hash, 1) * span);
        var idx = Chunk.Idx(x, y, z);
        blocks[idx] = Magnetite;
        state ??= new byte[Chunk.BlockCount];
        state[idx] = PebbleGenerator.StateFor(Math.Min(stones, MagnetiteMaxStones), 0);
    }

    // Whether some in-chunk face neighbor of (x, y, z) is open cave: air under its own column's top, so a cliff or a
    // ravine wall open to the sky keeps its rock
    private static bool FacesCave(ushort[] blocks, ColumnData column, int x, int y, int z, int wy) =>
        OpenCave(blocks, column, x - 1, y, z, wy) || OpenCave(blocks, column, x + 1, y, z, wy)
        || OpenCave(blocks, column, x, y - 1, z, wy - 1) || OpenCave(blocks, column, x, y + 1, z, wy + 1)
        || OpenCave(blocks, column, x, y, z - 1, wy) || OpenCave(blocks, column, x, y, z + 1, wy);

    private static bool OpenCave(ushort[] blocks, ColumnData column, int x, int y, int z, int wy) =>
        (uint)x < Chunk.Size && (uint)y < Chunk.Size && (uint)z < Chunk.Size
        && blocks[Chunk.Idx(x, y, z)] == BlockType.Air
        && column.Heights[(x << Chunk.SizeShift) | z] > wy;

    private static float Ramp(float value, float from, float full) => MathUtils.Clamp01((value - from) / (full - from));
}
