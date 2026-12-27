using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// The scattered dressing of the overworld's caves (CL-2, tuning <see cref="CaveLifeConfig"/>), one
/// pass over a chunk after the cave palette, every decision a hash of the cell and the seed read against the chunk's
/// own cells (a neighbor outside the chunk counts as closed, like <see cref="CaveBiomes.RoleAt"/>):
/// <list type="bullet">
/// <item><b>Cobwebs</b> in cave corners (an air cell under a ceiling and against a wall), in batches: a coarse
/// <see cref="ValueLattice"/> leaves most of the caves bare and webs the rest.</item>
/// <item><b>Pots</b> (the breakables a blade swing shatters, see <see cref="BlockType.CutBySwings"/>): clay pots and
/// now and then a tall urn on cave floors, mostly against a wall, in hoards on a coarser lattice of their own.</item>
/// <item><b>Vines</b> hanging from the ceilings near the surface of the biomes that grow them
/// (<see cref="BiomeTraits.HangsCaveVines"/>), each cell under a solid ceiling or the vine cell over it.</item>
/// <item><b>Loam</b>: under grassy land (<see cref="BiomeTraits.GrassFilled"/>) the faces of the plain caves near the
/// surface are dirt, their floors grass with ferns and tall grass, thick in lush pockets; the rock behind stays stone.</item>
/// <item><b>Ice</b>: in regions of the frozen caves the cave faces are ice, one cell deep, and still water freezes over.</item>
/// </list>
/// Dynamic worlds only (a Legacy world generates exactly what it did). The far LOD draws none of it.
/// </summary>
public static class CaveDressing
{
    private const ulong WebSalt = 0x3EB5UL;
    private const ulong PotSalt = 0x9075UL;
    private const ulong VineSalt = 0x71E5UL;
    private const ulong VineLengthSalt = 0x71E6UL;
    private const ulong LoamSalt = 0x10A3UL;
    private const ulong PlantSalt = 0x10A4UL;
    private const int WebClusterSalt = 0x3EB6;
    private const int PotClusterSalt = 0x9076;
    private const int LushSalt = 0x10A5;
    private const int IceSalt = 0x1CE5;

    private static readonly ushort Rock, Dirt, Grass, Moss, Fern, TallGrass, GlowFern, Vine, Cobweb, Pot, Urn;
    private static readonly ushort Ice, FrostStone, Permafrost, Water;

    // The ice cells of the chunk being stamped, gathered before any is written: ice does not occlude, so writing one
    // in place would make the rock behind it a cave face too and the glaze would eat inward
    [ThreadStatic] private static List<int>? t_ice;

    static CaveDressing()
    {
        ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
        Rock = Block("stone");
        Dirt = Block("dirt");
        Grass = Block("grass");
        Moss = Block("mossy_cobblestone");
        Fern = Block("fern");
        TallGrass = Block("tall_grass");
        GlowFern = Block("glow_fern");
        Vine = Block("jungle_vine");
        Cobweb = Block("cobweb");
        Pot = Block("clay_pot");
        Urn = Block("clay_urn");
        Ice = Block("ice");
        FrostStone = Block("frost_stone");
        Permafrost = Block("permafrost");
        Water = Block("water");
    }

    /// <summary>Every world y the pass can write in a chunk over <paramref name="column"/>: above the barrier, and
    /// never over the column tops (a plant stands at most on a floor one under its column's top).</summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(WorldGenerationConfig.BarrierTopY + 1, column.MaxHeight);

    /// <summary>The self-contained pass: classifies the chunk into a fresh map and dresses from it.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        var map = new CaveBiomeMap();
        Stamp(blocks, column, CaveBiomes.Fill(map, column, worldX0, worldY0, worldZ0) ? map : null,
            worldX0, worldY0, worldZ0);
    }

    /// <summary>
    /// Dresses the chunk at world origin (worldX0, worldY0, worldZ0). <paramref name="caves"/> is its cave biome map,
    /// null when every cell is plain. Runs after the cave palette, so loam takes only the stone the palette left and
    /// ice only the frozen caves' own rock.
    /// </summary>
    public static void Stamp(ushort[] blocks, ColumnData column, CaveBiomeMap? caves, int worldX0, int worldY0,
        int worldZ0)
    {
        var cells = caves?.Cells;
        var frozen = caves?.Has(CaveBiome.FrozenEcho) == true;
        var ice = t_ice ??= [];
        ice.Clear();
        var bottom = Math.Max(0, WorldGenerationConfig.BarrierTopY + 1 - worldY0);
        // A volcano's dungeon owns its box: no web, vine, pot or loam inside it
        var volcano = VolcanoStamp.DungeonOver(worldX0, worldY0, worldZ0);

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var height = column.Heights[ci];
            // Nothing over the column's top is a cave; the top cell itself is the ground (a funky column's hollows
            // are open air under the sky, not a cave either)
            var top = Math.Min(Chunk.SizeMask, column.UndergroundTop(ci) - 1 - worldY0);
            if (top < bottom) continue;

            var surface = column.Biomes[ci];
            var soil = BiomeTraits.GrassFilled(surface);
            var vineRate = !BiomeTraits.HangsCaveVines(surface) ? 0
                : surface == Biome.Jungle ? CaveLifeConfig.VineJungleRate : CaveLifeConfig.VineRate;
            int wx = worldX0 + x, wz = worldZ0 + z;
            // The rock round a mountain trail's carved room stays bare
            var trail = column.Trails is { } trails && trails.FloorAt(ci, out _) != TrailFloor.None;
            var loamDepth = soil && !trail
                ? CaveLifeConfig.LoamDepth + (int)(HellBiomes.Hash(wx, 0, wz, LoamSalt) % (CaveLifeConfig.LoamDepthJitter + 1))
                : 0;

            for (var y = top; y >= bottom; y--)
            {
                var idx = Chunk.Idx(x, y, z);
                var id = blocks[idx];
                var wy = worldY0 + y;
                if (volcano.Exists && VolcanoShape.InDeepBox(volcano, wx, wy, wz, wx, wy, wz)) continue;
                var depth = height - wy;
                var cave = cells is null ? CaveBiome.Plain : (CaveBiome)cells[idx];

                if (id == BlockType.Air)
                {
                    DressAir(blocks, column, ci, x, y, z, wx, wy, wz, depth, cave, vineRate);
                    continue;
                }

                if (id == Rock && cave == CaveBiome.Plain && depth <= loamDepth)
                {
                    DressLoam(blocks, column, x, y, z, wx, wy, wz);
                    continue;
                }

                if (frozen && cave == CaveBiome.FrozenEcho && Ices(blocks, id, x, y, z, wx, wy, wz))
                    ice.Add(idx);
            }
        }

        foreach (var idx in ice) blocks[idx] = Ice;
    }

    // An air cell on a floor: a pot now and then. Under a ceiling: a vine near the surface of a column that grows
    // them, else a web in a corner
    private static void DressAir(ushort[] blocks, ColumnData column, int ci, int x, int y, int z, int wx, int wy, int wz,
        int depth, CaveBiome cave,
        int vineRate)
    {
        if (TryPot(blocks, column, ci, x, y, z, wx, wy, wz, depth, cave)) return;
        if (y >= Chunk.SizeMask) return;
        var above = blocks[Chunk.Idx(x, y + 1, z)];
        // A ceiling of rock or soil: nothing hangs under a root or a buried log
        if (!BlockType.IsSolid(above) || !BlockType.Occludes(above) || BlockType.IsTreeWood(above)) return;

        if (vineRate > 0 && depth <= CaveLifeConfig.VineMaxDepth
            && HellBiomes.Hash(wx, wy, wz, VineSalt) % (ulong)vineRate == 0)
        {
            var length = 1 + (int)(HellBiomes.Hash(wx, wy, wz, VineLengthSalt) % CaveLifeConfig.VineMaxLength);
            for (var ly = y; ly >= 0 && ly > y - length && blocks[Chunk.Idx(x, ly, z)] == BlockType.Air; ly--)
                blocks[Chunk.Idx(x, ly, z)] = Vine;
            return;
        }

        if (depth < CaveLifeConfig.WebMinDepth || cave == CaveBiome.MagmaDeep || !AgainstWall(blocks, x, y, z)) return;
        var chance = WebChanceAt(wx, wy, wz);
        if (chance > 0f && SplitMix64.Unit(HellBiomes.Hash(wx, wy, wz, WebSalt), 0) < chance
            && !InSeaHollow(column, ci, wx, wy, wz))
            blocks[Chunk.Idx(x, y, z)] = Cobweb;
    }

    // A sea cliff's hollow (a grotto, an arch, the lean over the sea) lies under its column's top but opens on the sea
    // and the sky: no webs or pots in it or in a cave pocket open on it, only what grows (asked last, for the rare
    // cell that rolled one)
    internal static bool InSeaHollow(ColumnData column, int ci, int wx, int wy, int wz) =>
        column.SeaCliffs is not null && SeaCliffCarver.HollowsAtOrBeside(column, wx, wy, wz, ci);

    /// <summary>The share of cave corners webbed around world cell (x, y, z): 0 through most of the caves, rising to
    /// <see cref="CaveLifeConfig.WebChance"/> at the heart of a cluster.</summary>
    internal static float WebChanceAt(int x, int y, int z) =>
        CaveLifeConfig.WebChance * ClusterAt(x, y, z, CaveLifeConfig.WebClusterSpacing, WebClusterSalt,
            CaveLifeConfig.WebClusterFrom, CaveLifeConfig.WebClusterFull);

    /// <summary>The share of cave floor cells against a wall that hold a pot around world cell (x, y, z): 0 through
    /// most of the caves, rising to <see cref="CaveLifeConfig.PotChance"/> at the heart of a hoard.</summary>
    internal static float PotChanceAt(int x, int y, int z) =>
        CaveLifeConfig.PotChance * ClusterAt(x, y, z, CaveLifeConfig.PotClusterSpacing, PotClusterSalt,
            CaveLifeConfig.PotClusterFrom, CaveLifeConfig.PotClusterFull);

    // How deep world cell (x, y, z) lies in a batch of a lattice: 0 under from, easing to 1 at full
    private static float ClusterAt(int x, int y, int z, float spacing, int salt, float from, float full)
    {
        var cluster = ValueLattice.Sample(x + 0.5f, y + 0.5f, z + 0.5f, spacing, salt);
        return MathUtils.SmoothStep(MathUtils.Clamp01((cluster - from) / (full - from)));
    }

    // An air cell standing on a rock or soil floor below the cave mouths, in a hoard: a pot, against a wall more
    // often than out in the open, now and then a tall urn. Never in the magma deep, whose floors run with lava
    private static bool TryPot(ushort[] blocks, ColumnData column, int ci, int x, int y, int z, int wx, int wy, int wz,
        int depth, CaveBiome cave)
    {
        if (y == 0 || depth < CaveLifeConfig.PotMinDepth || cave == CaveBiome.MagmaDeep) return false;
        var below = blocks[Chunk.Idx(x, y - 1, z)];
        if (!BlockType.IsSolid(below) || !BlockType.Occludes(below) || BlockType.IsTreeWood(below)) return false;
        var chance = PotChanceAt(wx, wy, wz);
        if (chance <= 0f) return false;
        if (!AgainstWall(blocks, x, y, z)) chance *= CaveLifeConfig.PotOpenFloorShare;
        var hash = HellBiomes.Hash(wx, wy, wz, PotSalt);
        if (SplitMix64.Unit(hash, 0) >= chance || InSeaHollow(column, ci, wx, wy, wz)) return false;
        blocks[Chunk.Idx(x, y, z)] = SplitMix64.Unit(hash, 1) * CaveLifeConfig.UrnRate < 1f ? Urn : Pot;
        return true;
    }

    // Whether some in-chunk cell beside (x, y, z) is closed rock
    private static bool AgainstWall(ushort[] blocks, int x, int y, int z) =>
        (x > 0 && BlockType.Occludes(blocks[Chunk.Idx(x - 1, y, z)]))
        || (x < Chunk.SizeMask && BlockType.Occludes(blocks[Chunk.Idx(x + 1, y, z)]))
        || (z > 0 && BlockType.Occludes(blocks[Chunk.Idx(x, y, z - 1)]))
        || (z < Chunk.SizeMask && BlockType.Occludes(blocks[Chunk.Idx(x, y, z + 1)]));

    // A plain stone cell near the top of a grassy column: grass under open cave (with a plant now and then), dirt
    // over or beside it. A side counts only where the open cell is itself underground (under its own column's top),
    // so a cliff or a ravine wall open to the sky keeps its stone
    private static void DressLoam(ushort[] blocks, ColumnData column, int x, int y, int z, int wx, int wy, int wz)
    {
        var idx = Chunk.Idx(x, y, z);
        if (y < Chunk.SizeMask && !BlockType.Occludes(blocks[idx + Chunk.Size]))
        {
            var above = blocks[idx + Chunk.Size];
            // Grass does not grow under a pool or lava; a plant already there keeps its floor
            blocks[idx] = BlockType.IsFluid(above) ? Dirt : Grass;
            if (above == BlockType.Air) blocks[idx + Chunk.Size] = PlantAt(wx, wy + 1, wz);
            return;
        }

        var faces = y > 0 && !BlockType.Occludes(blocks[idx - Chunk.Size]);
        faces = faces || OpenUnderground(blocks, column, x - 1, y, z, wy) || OpenUnderground(blocks, column, x + 1, y, z, wy)
                || OpenUnderground(blocks, column, x, y, z - 1, wy) || OpenUnderground(blocks, column, x, y, z + 1, wy);
        if (!faces) return;
        blocks[idx] = HellBiomes.Hash(wx, wy, wz, LoamSalt) % CaveLifeConfig.LoamAccentRate == 0 ? Moss : Dirt;
    }

    private static bool OpenUnderground(ushort[] blocks, ColumnData column, int x, int y, int z, int wy) =>
        (uint)x < Chunk.Size && (uint)z < Chunk.Size
        && !BlockType.Occludes(blocks[Chunk.Idx(x, y, z)])
        && column.Heights[(x << Chunk.SizeShift) | z] > wy;

    // What grows in the air cell (x, y, z) over a fresh grass floor: nothing mostly, more in a lush pocket
    private static ushort PlantAt(int x, int y, int z)
    {
        var lush = ValueLattice.Sample(x + 0.5f, y + 0.5f, z + 0.5f, CaveLifeConfig.LushSpacing, LushSalt);
        var chance = MathUtils.Lerp(CaveLifeConfig.PlantChance, CaveLifeConfig.LushPlantChance,
            MathUtils.SmoothStep(MathUtils.Clamp01((lush - 0.5f) * 4f)));
        var hash = HellBiomes.Hash(x, y, z, PlantSalt);
        if (SplitMix64.Unit(hash, 0) >= chance) return BlockType.Air;
        var pick = (hash >> 8) % (ulong)CaveLifeConfig.GlowFernRate;
        return pick == 0 ? GlowFern : pick % 2 == 0 ? Fern : TallGrass;
    }

    /// <summary>Whether world cell (x, y, z) lies in an ice region of the frozen caves.</summary>
    internal static bool InIceRegion(int x, int y, int z) =>
        ValueLattice.Sample(x + 0.5f, y + 0.5f, z + 0.5f, CaveLifeConfig.IceRegionSpacing, IceSalt)
        >= CaveLifeConfig.IceRegionFrom;

    // Whether a frozen cave's cell turns to ice: its rock where it faces the cave, and the top of still water
    private static bool Ices(ushort[] blocks, ushort id, int x, int y, int z, int wx, int wy, int wz)
    {
        if (id == Water)
            return y < Chunk.SizeMask && blocks[Chunk.Idx(x, y + 1, z)] == BlockType.Air && InIceRegion(wx, wy, wz);
        if (id != FrostStone && id != Permafrost) return false;
        return CaveBiomes.RoleAt(blocks, x, y, z) != CaveCellRole.Interior && InIceRegion(wx, wy, wz);
    }
}
