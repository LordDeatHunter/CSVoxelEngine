using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Desert;

/// <summary>
/// A large bleached skeleton lying on the Dynamic desert's dead sand (<see cref="DesertZones.IsDead"/>): a spine of
/// bone blocks along one of the four axes, a ribcage arching up from its front half (the ribs shrinking toward the
/// tail, a few weathered away), and a bleached skull past the head end. At most one per
/// 2^<see cref="DesertConfig.SkeletonCellShift"/>-block cell, decided by a pure hash of (cell, seed) and the
/// site's pure ground heights (<see cref="ColumnCache"/>), so every chunk the skeleton crosses stamps the same
/// cells, clipped at its border. Into air only; a rib cell below its column's ground stays buried.
/// </summary>
public static class DesertSkeletons
{
    private const int Salt = 0x534B454C; // SKEL

    private static readonly ushort BoneBlock = ContentRegistry.RequireBlock("bone_block").Id;
    private static readonly ushort SkullBlock = ContentRegistry.RequireBlock("bleached_skull").Id;

    /// <summary>The tallest rib, in cells above the spine.</summary>
    internal const int RibHeight = 3;

    /// <summary>How far a skeleton's cells reach from its site column, horizontally.</summary>
    internal const int Reach = DesertConfig.SkeletonMaxLength / 2 + 2;

    // The rib arcs by height: (across, up) cells on one side of the spine, mirrored to the other, each face-joined
    // to the next, curling back in over the spine at the top with a one-cell gap between the two tips
    private static readonly (int Across, int Up)[][] Ribs =
    [
        [(1, 0), (2, 0), (2, 1), (1, 1)],
        [(1, 0), (2, 0), (2, 1), (2, 2), (1, 2)],
        [(1, 0), (2, 0), (2, 1), (2, 2), (2, 3), (1, 3)],
    ];

    /// <summary>One skeleton: its middle column, the unit step from tail to head along an axis, its spine
    /// length and the hash its weathering reads.</summary>
    internal readonly record struct Skeleton(int X, int Z, int DirX, int DirZ, int Length, ulong Hash)
    {
        /// <summary>The spine's i-th column, 0 at the tail.</summary>
        internal (int X, int Z) Spine(int i) => (X + DirX * (i - Length / 2), Z + DirZ * (i - Length / 2));
    }

    /// <summary>The skeleton a cell's hash places, before any terrain check, or false for the many cells without one.</summary>
    internal static bool TryGetCandidate(int cellX, int cellZ, out Skeleton skeleton)
    {
        skeleton = default;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(h, 0) >= DesertConfig.SkeletonChance) return false;
        var shift = DesertConfig.SkeletonCellShift;
        var inner = (1 << shift) - 2 * Reach;
        var x = (cellX << shift) + Reach + (int)(SplitMix64.Mix(h + 1) % (ulong)inner);
        var z = (cellZ << shift) + Reach + (int)(SplitMix64.Mix(h + 2) % (ulong)inner);
        var heading = (int)(SplitMix64.Mix(h + 3) & 3);
        var (dirX, dirZ) = heading switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
        var length = DesertConfig.SkeletonMinLength
                     + (int)(SplitMix64.Mix(h + 4) % (ulong)(DesertConfig.SkeletonMaxLength - DesertConfig.SkeletonMinLength + 1));
        skeleton = new Skeleton(x, z, dirX, dirZ, length, SplitMix64.Mix(h + 5));
        return true;
    }

    /// <summary>
    /// The skeleton a cell holds, or false: the candidate must lie on dead desert sand (the stored biome and the
    /// life field), out of every feature exclusion, dry, its whole spine on soiled desert columns within
    /// <see cref="DesertConfig.SkeletonMaxStep"/> of the middle's ground and room above for the ribs. Pure.
    /// </summary>
    internal static bool TryGetSite(int cellX, int cellZ, out Skeleton skeleton)
    {
        if (!TryGetCandidate(cellX, cellZ, out skeleton)) return false;
        var s = skeleton;
        if (FeatureExclusion.Intersects(s.X - Reach, s.Z - Reach, s.X + Reach, s.Z + Reach)) return false;
        if (TerrainGenerator.FloraBiomeAt(s.X, s.Z) != Biome.Desert) return false;
        if (!DesertZones.IsDead(DesertZones.Life(s.X, s.Z))) return false;
        var ground = HeightAt(s.X, s.Z);
        if (TerrainGenerator.IsWaterColumn(s.X, s.Z, ground) || !SurfaceClearance.Allows(ground, RibHeight + 1))
            return false;
        int low = ground, high = ground;
        for (var i = 0; i < s.Length; i++)
        {
            var (x, z) = s.Spine(i);
            // Every vertebra lies on soiled desert ground (sand), never a bare-rock range or mesa column
            if (!IsDesertSand(x, z)) return false;
            var h = HeightAt(x, z);
            low = Math.Min(low, h);
            high = Math.Max(high, h);
        }
        return high - low <= DesertConfig.SkeletonMaxStep;
    }

    /// <summary>Every cell a skeleton writes (world coordinates and block), before the into-air and buried checks:
    /// each vertebra lies on its own column's ground, its ribs arch up from it, and the skull lies past the head.
    /// The shape's test seam.</summary>
    internal static IEnumerable<(int X, int Y, int Z, ushort Block)> Cells(Skeleton s)
    {
        for (var i = 0; i < s.Length; i++)
        {
            var (x, z) = s.Spine(i);
            yield return (x, HeightAt(x, z) + 1, z, BoneBlock);
        }
        // Ribs on every second vertebra of the front 60 %, tallest at the chest, shrinking toward the tail
        var first = s.Length - 3;
        var last = s.Length * 2 / 5;
        var rib = 0;
        for (var i = first; i >= last; i -= 2, rib++)
        {
            var arc = Ribs[Math.Max(0, Ribs.Length - 1 - rib / 2)];
            var (x, z) = s.Spine(i);
            var baseY = HeightAt(x, z) + 1;
            for (var side = -1; side <= 1; side += 2)
            {
                // A weathered skeleton has lost a few ribs
                if (((s.Hash >> ((rib * 2 + (side + 1) / 2) % 60)) & 7) == 0) continue;
                foreach (var (across, up) in arc)
                    yield return (x - s.DirZ * across * side, baseY + up, z + s.DirX * across * side, BoneBlock);
            }
        }
        var (headX, headZ) = s.Spine(s.Length - 1);
        yield return (headX + s.DirX, HeightAt(headX + s.DirX, headZ + s.DirZ) + 1, headZ + s.DirZ, SkullBlock);
    }

    /// <summary>Stamps every skeleton reaching this chunk into its air cells, clipped at its border, leaving a cell
    /// below its column's ground buried. Runs on a generation worker thread.</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;
        var shift = DesertConfig.SkeletonCellShift;
        for (var cellX = (worldX0 - Reach) >> shift; cellX <= (worldX0 + Chunk.Size - 1 + Reach) >> shift; cellX++)
        for (var cellZ = (worldZ0 - Reach) >> shift; cellZ <= (worldZ0 + Chunk.Size - 1 + Reach) >> shift; cellZ++)
        {
            if (!TryGetCandidate(cellX, cellZ, out var candidate)) continue;
            if (candidate.X + Reach < worldX0 || candidate.X - Reach >= worldX0 + Chunk.Size
                || candidate.Z + Reach < worldZ0 || candidate.Z - Reach >= worldZ0 + Chunk.Size) continue;
            if (!TryGetSite(cellX, cellZ, out var skeleton)) continue;
            foreach (var (x, y, z, block) in Cells(skeleton))
            {
                var lx = x - worldX0;
                var ly = y - worldY0;
                var lz = z - worldZ0;
                if ((uint)lx >= Chunk.Size || (uint)ly >= Chunk.Size || (uint)lz >= Chunk.Size) continue;
                if (y <= HeightAt(x, z)) continue;
                var index = Chunk.Idx(lx, ly, lz);
                if (blocks[index] == BlockType.Air) blocks[index] = block;
            }
        }
    }

    /// <summary>
    /// The world-y band <see cref="Stamp"/> can write, given the tallest ground within <see cref="Reach"/> of the
    /// chunk: a vertebra or the skull lies one above its column's ground and a rib reaches <see cref="RibHeight"/> above
    /// its vertebra; its site may lie in a neighbor chunk column, so only the upper bound is used.
    /// </summary>
    internal static StampBand WriteBand(int neighborhoodMaxHeight) =>
        new(int.MinValue, neighborhoodMaxHeight + 1 + RibHeight);

    private static bool IsDesertSand(int x, int z)
    {
        var column = ColumnCache.Get(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
        var i = VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z));
        return column.Biomes[i] == Biome.Desert && column.DirtDepth[i] > 0;
    }

    private static int HeightAt(int x, int z) =>
        ColumnCache.GetHeights(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z))
            [VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
}
