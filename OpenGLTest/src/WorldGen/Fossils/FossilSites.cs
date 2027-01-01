using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Mires;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.WorldGen.Fossils;

/// <summary>
/// Where the dinosaurs' bones lie (<see cref="FossilFind"/>), half buried each: in the floor and the walls of the underground
/// jungle, at most one to a square of columns, a small one at the edge of some of its tar pits, and in the foot of some of the
/// desert's rocks (<see cref="DesertRockSites"/>). Every site is a pure function of its square and the seed, so each chunk a
/// find crosses writes its own share of it. Dynamic worlds only.
/// </summary>
internal static class FossilSites
{
    private const int JungleSalt = 0x464F5331;
    private const int TarSalt = 0x464F5332;
    private const int DesertSalt = 0x464F5333;

    // How far over the ground a find in a desert rock can reach: what is climbed of its steps, and the skull
    private const int DesertRockSpan = FossilConfig.DesertClimb + 1 + FossilFind.Height;

    // A wall's skull looks this far into the rock behind its site's column
    private const int WallDepth = 2;

    // How far a large skull is pushed into a desert rock's wall before it is whole behind it: its snout still stands out, a
    // small one's would not
    private const int Press = 2;

    private static readonly GenerationalCache<(int X, int Z), FossilFind?> Jungle =
        new(WorldGenerationConfig.ColumnCacheCapacity, WorldGenerationConfig.ColumnCacheGenerations);
    private static readonly GenerationalCache<(int X, int Z), FossilFind?> Tar =
        new(WorldGenerationConfig.ColumnCacheCapacity, WorldGenerationConfig.ColumnCacheGenerations);
    private static readonly GenerationalCache<(int X, int Z), FossilFind?> Desert =
        new(WorldGenerationConfig.ColumnCacheCapacity, WorldGenerationConfig.ColumnCacheGenerations);

    private static readonly Func<(int X, int Z), FossilFind?> BuildJungleFor = static key => BuildJungle(key.X, key.Z);
    private static readonly Func<(int X, int Z), FossilFind?> BuildTarFor = static key => BuildTar(key.X, key.Z);
    private static readonly Func<(int X, int Z), FossilFind?> BuildDesertFor = static key => BuildDesert(key.X, key.Z);

    internal static void ResetCache()
    {
        Jungle.Clear();
        Tar.Clear();
        Desert.Clear();
    }

    /// <summary>The find of a square of the underground jungle, or null.</summary>
    internal static FossilFind? InJungle(int squareX, int squareZ) => Jungle.GetOrAdd((squareX, squareZ), BuildJungleFor);

    /// <summary>The find of a <see cref="DesertRockSites"/> cell, or null.</summary>
    internal static FossilFind? InDesert(int squareX, int squareZ) => Desert.GetOrAdd((squareX, squareZ), BuildDesertFor);

    /// <summary>Writes the chunk's share of the underground jungle's finds: over its dug and planted ground, under its trees.</summary>
    internal static void StampJungle(ushort[] blocks, byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        const int cell = FossilConfig.JungleCell;
        for (var x = Square(worldX0 - FossilFind.Reach, cell); x <= Square(worldX0 + Chunk.SizeMask + FossilFind.Reach, cell); x++)
        for (var z = Square(worldZ0 - FossilFind.Reach, cell); z <= Square(worldZ0 + Chunk.SizeMask + FossilFind.Reach, cell); z++)
            InJungle(x, z)?.Write(blocks, state, worldX0, worldY0, worldZ0);

        int chunkX = worldX0 >> Chunk.SizeShift, chunkZ = worldZ0 >> Chunk.SizeShift;
        for (var x = chunkX - 1; x <= chunkX + 1; x++)
        for (var z = chunkZ - 1; z <= chunkZ + 1; z++)
            Tar.GetOrAdd((x, z), BuildTarFor)?.Write(blocks, state, worldX0, worldY0, worldZ0);
    }

    /// <summary>Writes the chunk's share of the desert's finds.</summary>
    internal static void StampDesert(ushort[] blocks, byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        const int cell = DesertRockConfig.CellBlocks;
        var reach = DesertRockForms.Reach + FossilFind.Reach;
        for (var x = Square(worldX0 - reach, cell); x <= Square(worldX0 + Chunk.SizeMask + reach, cell); x++)
        for (var z = Square(worldZ0 - reach, cell); z <= Square(worldZ0 + Chunk.SizeMask + reach, cell); z++)
            InDesert(x, z)?.Write(blocks, state, worldX0, worldY0, worldZ0);
    }

    /// <summary>The rows <see cref="StampDesert"/> can write, given the tallest ground near the chunk.</summary>
    internal static StampBand DesertBand(int neighborhoodMaxHeight) => new(int.MinValue, neighborhoodMaxHeight + DesertRockSpan);

    private static int Square(int world, int cell) => MathUtils.FloorToInt(world / (float)cell);

    private static FossilFind? BuildJungle(int squareX, int squareZ)
    {
        const int cell = FossilConfig.JungleCell;
        const int room = cell - 2 * FossilFind.Reach;
        var h = SplitMix64.Hash(squareX, squareZ, WorldGenerationConfig.Seed ^ JungleSalt);
        if (SplitMix64.Unit(h, 0) >= FossilConfig.JungleChance) return null;
        var dinosaur = FossilFind.Pick(SplitMix64.Unit(h, 1), small: false);
        var inWall = SplitMix64.Unit(h, 2) < FossilConfig.WallShare;
        for (var i = 0; i < FossilConfig.JungleTries; i++)
        {
            var roll = SplitMix64.Mix(h + (ulong)i + 1);
            var x = squareX * cell + FossilFind.Reach + (int)(SplitMix64.Unit(roll, 0) * room);
            var z = squareZ * cell + FossilFind.Reach + (int)(SplitMix64.Unit(roll, 1) * room);
            if ((inWall ? InWall(dinosaur, x, z, roll) : InFloor(dinosaur, x, z, roll)) is { } find) return find;
        }
        return null;
    }

    // Level, dry ground off the trails with room over it: a skull sunk to its teeth or a rib cage to its spine
    private static FossilFind? InFloor(int dinosaur, int x, int z, ulong h)
    {
        var column = UnderJungleLand.ColumnAt(x, z);
        if (!column.IsOpen || column.OnTrail) return null;
        var radius = dinosaur >= 2 ? 3 : 2;
        if (!UnderJungleLand.IsOpenGround(x, z, radius, FossilConfig.Headroom, slope: 1) || NearGate(x, z)) return null;
        return Lying(dinosaur, x, column.Floor - 1, z, h);
    }

    private static FossilFind Lying(int dinosaur, int x, int y, int z, ulong h)
    {
        var heading = (int)(SplitMix64.Unit(h, 2) * 4) & 3;
        return SplitMix64.Unit(h, 3) < 0.5f
            ? FossilFind.Skull(dinosaur, x, y, z, heading)
            : FossilFind.Ribs(dinosaur, x, y, z, heading, SplitMix64.Mix(h + 7));
    }

    // The first wall from the column along a heading, whole behind the skull: it looks back out of it at the column, a little
    // over the ground
    private static FossilFind? InWall(int dinosaur, int x, int z, ulong h)
    {
        var column = UnderJungleLand.ColumnAt(x, z);
        if (!column.IsOpen || column.HasWater || column.OnTrail || NearGate(x, z)) return null;
        var heading = (int)(SplitMix64.Unit(h, 2) * 4) & 3;
        var (dirX, dirZ) = heading switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
        var y = column.Floor + (int)(SplitMix64.Unit(h, 3) * 3);
        if (y + FossilFind.Height > column.Roof) return null;
        // The site stays inside its square, whatever way it looks for its wall
        for (var step = 1; step <= FossilFind.Reach; step++)
        {
            var (wx, wz) = (x + dirX * step, z + dirZ * step);
            if (UnderJungleLand.ColumnAt(wx, wz).Opens(y + 1)) continue;
            for (var into = 0; into <= WallDepth; into++)
            for (var across = -1; across <= 1; across++)
            {
                var behind = UnderJungleLand.ColumnAt(wx + dirX * into - dirZ * across, wz + dirZ * into + dirX * across);
                for (var up = 0; up < FossilFind.Height; up++)
                    if (behind.Opens(y + up)) return null;
            }
            return FossilFind.Skull(dinosaur, wx, y, wz, (heading + 2) & 3);
        }
        return null;
    }

    private static bool NearGate(int x, int z) =>
        JungleShrinePlacement.MeetsGate(x - FossilFind.Reach, z - FossilFind.Reach, x + FossilFind.Reach, z + FossilFind.Reach);

    // On the first firm ground from a tar pit's middle out along a heading
    private static FossilFind? BuildTar(int chunkX, int chunkZ)
    {
        if (UnderJungleMires.InColumn(chunkX, chunkZ) is not { Kind: MireKind.Tar } pit) return null;
        var h = SplitMix64.Hash(chunkX, chunkZ, WorldGenerationConfig.Seed ^ TarSalt);
        if (SplitMix64.Unit(h, 0) >= FossilConfig.TarChance) return null;
        var heading = (int)(SplitMix64.Unit(h, 1) * 4) & 3;
        var (dirX, dirZ) = heading switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
        for (var step = 1; step <= Chunk.Size - FossilFind.Reach; step++)
        {
            var (x, z) = (pit.X + dirX * step, pit.Z + dirZ * step);
            if (!UnderJungleLand.IsOpenGround(x, z, 1, FossilConfig.Headroom, slope: 1)) continue;
            var column = UnderJungleLand.ColumnAt(x, z);
            if (column.OnTrail || NearGate(x, z)) return null;
            return Lying(FossilFind.Pick(SplitMix64.Unit(h, 2), small: true), x, column.Floor - 1, z, SplitMix64.Mix(h));
        }
        return null;
    }

    // A skull in the foot of a desert rock, looking out over the sand: from the edge of the formation's box in to its middle,
    // over its low steps, to the first wall that is whole behind it
    private static FossilFind? BuildDesert(int cellX, int cellZ)
    {
        if (DesertRockSites.SiteAt(cellX, cellZ) is not { } rock || DesertRockSites.InHollow(rock)) return null;
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ DesertSalt);
        if (SplitMix64.Unit(h, 0) >= FossilConfig.DesertChance) return null;
        var dinosaur = FossilFind.Pick(SplitMix64.Unit(h, 1), small: false);
        var first = (int)(SplitMix64.Unit(h, 2) * 4);
        for (var i = 0; i < FossilConfig.DesertTries; i++)
            if (InRock(rock, dinosaur, (first + i) & 3, SplitMix64.Unit(h, 3 + i) - 0.5f) is { } find) return find;
        return null;
    }

    private static FossilFind? InRock(DesertRockSite rock, int dinosaur, int heading, float aside)
    {
        var (dirX, dirZ) = heading switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
        var (halfX, halfZ) = ((rock.Box.MaxX - rock.Box.MinX) / 2, (rock.Box.MaxZ - rock.Box.MinZ) / 2);
        // Off the middle by up to a quarter of the box's width to either side
        var x = rock.Box.MinX + halfX - dirX * (halfX + 1) - (int)(dirZ * halfX * aside);
        var z = rock.Box.MinZ + halfZ - dirZ * (halfZ + 1) + (int)(dirX * halfZ * aside);
        int sand = GroundAt(x, z), ground = sand, pressed = 0;
        for (var step = 0; step <= (dirX != 0 ? halfX : halfZ); step++)
        {
            x += dirX;
            z += dirZ;
            // The rock counts as its column's ground
            var top = GroundAt(x, z);
            if (!rock.Contains(x, top, z))
            {
                (sand, ground, pressed) = (top, top, 0);
                continue;
            }
            if (IsWhole(rock, x, ground + 1, z, dirX, dirZ)) return FossilFind.Skull(dinosaur, x, ground + 1, z, (heading + 2) & 3);
            // Over a low step, or a little into a wall that leans or bends away
            if (top - sand <= FossilConfig.DesertClimb) (ground, pressed) = (top, 0);
            else if (dinosaur < 2 || ++pressed > Press) return null;
        }
        return null;
    }

    private static bool IsWhole(DesertRockSite rock, int x, int y, int z, int dirX, int dirZ)
    {
        // These walls lean back, so the first column may be lower than the skull
        for (var into = 1; into <= WallDepth; into++)
        for (var across = -1; across <= 1; across++)
        for (var up = 0; up < FossilFind.Height - 1; up++)
            if (!rock.Contains(x + dirX * into - dirZ * across, y + up, z + dirZ * into + dirX * across)) return false;
        return true;
    }

    private static int GroundAt(int x, int z) =>
        ColumnCache.Get(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z))
            .Heights[VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
}
