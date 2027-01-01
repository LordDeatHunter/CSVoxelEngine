using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Ocean;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// The sea cliff coast's block stage (after the cave carvers, before the ores): repaints the cliff's rock (the pale
/// rock in bands with a few gray stone ones on a warm or temperate coast, plain stone on a cold one, which the cliff
/// strata dress later), leans the face out over its foot with a notch at the waterline and vertical grooves, piles
/// rubble at the foot, and cuts the sites' hollows (<see cref="SeaCliffSiteShapes"/>). A hollowed cell under or at sea
/// level becomes still sea water (a source, state 0), so a grotto's water rests at the sea's level and never flows
/// at load: nothing it touches is open air at or below its level (a carved cave that meets it there is sealed with rock).
/// Deeper in a grotto, patches of glow moss on the floor under the water light it turquoise from below (the blue grotto). Everything is a pure function of position, the seed
/// and the chunk column's <see cref="SeaCliffColumns"/>; <see cref="CarvesAt"/> is the exact point twin of the hollows.
/// </summary>
internal static class SeaCliffCarver
{
    private static FastNoiseLite _leanNoise = null!;
    private static FastNoiseLite _roughNoise = null!;
    private static FastNoiseLite _bumpNoise = null!;
    private static FastNoiseLite _glowNoise = null!;

    static SeaCliffCarver() => Reseed();

    /// <summary>Rebuilds the noises from the current seed (called by <see cref="SeaCliffs.Reseed"/>).</summary>
    internal static void Reseed()
    {
        _leanNoise = TerrainNoise.MakeNoise(313, SeaCliffConfig.LeanFrequency);
        _bumpNoise = TerrainNoise.MakeNoise(314, SeaCliffConfig.RubbleFrequency);
        _roughNoise = TerrainNoise.MakeNoise(315, SeaCliffConfig.FaceRoughFrequency);
        _glowNoise = TerrainNoise.MakeNoise(316, SeaCliffConfig.GlowPatchFrequency);
    }

    private const int Sea = WorldGenerationConfig.SeaLevel;

    /// <summary>The lowest y the stage writes (the rock repaint's floor).</summary>
    private const int LowestY = Sea - SeaCliffConfig.RockDepth;

    /// <summary>Every world y the stage can write over <paramref name="column"/>: hollows and the repaint only at or under
    /// a column's height, rubble and shelves at most a block over the sea, nothing under the repaint's floor.</summary>
    internal static StampBand WriteBand(ColumnData column) => column.SeaCliffs is null
        ? new StampBand(0, -1)
        : new StampBand(LowestY, Math.Max(column.MaxHeight, Sea + 1));

    /// <summary>Runs the stage on one chunk; a no-op for a chunk column the cliff coast does not reach.</summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int lowerBoundY, int worldZ0)
    {
        var cliffs = column.SeaCliffs;
        if (cliffs is null || !WriteBand(column).Reaches(lowerBoundY)) return;

        Span<SeaCliffSite> sites = stackalloc SeaCliffSite[16];
        var count = SeaCliffSites.InBox(worldX0, worldZ0, worldX0 + SizeMask, worldZ0 + SizeMask, sites);

        var stone = TerrainGenerator.RockBlock;
        var pale = TerrainGenerator.SandstoneBlock;
        var water = TerrainGenerator.SeaBlock;
        var grotto = HasGrotto(sites, count);
        for (var x = 0; x < Size; x++)
        for (var z = 0; z < Size; z++)
        {
            var i = (x << SizeShift) | z;
            int wx = worldX0 + x, wz = worldZ0 + z;
            var height = column.Heights[i];
            var strength = cliffs.Strength[i];
            var distance = cliffs.FaceDistance[i];
            var lean = float.IsNaN(distance) ? 0f : Lean(sites, count, wx, wz, strength);
            var bump = _bumpNoise.GetNoise(wx, wz);
            // A cliff prow of charred land stays the dark rock of the wall it grows from
            var plain = cliffs.Cold[i] || column.Biomes[i] == Biome.Charred && column.IsProw(i);
            var rock = plain ? stone : pale;
            var rubbleTop = RubbleTop(height, strength, distance, bump);

            for (var ly = 0; ly < Size; ly++)
            {
                var y = lowerBoundY + ly;
                if (y < LowestY) continue;
                var idx = Idx(x, ly, z);
                var op = Cell(sites, count, wx, y, wz, height, strength, distance, lean, bump);
                if (op == SeaCliffCell.Hollow && y <= height)
                {
                    blocks[idx] = y <= Sea ? water : BlockType.Air;
                    continue;
                }
                if (op == SeaCliffCell.Rock || y <= rubbleTop)
                {
                    if (y > height && (blocks[idx] == water || blocks[idx] == BlockType.Air)) blocks[idx] = rock;
                    continue;
                }
                // A cave the carvers cut that meets the grotto water at or under its level is sealed, so the water
                // stays still instead of draining into the cave
                if (y <= Sea && y <= height && blocks[idx] == BlockType.Air && TouchesWater(column, worldX0, worldZ0, wx, y, wz))
                {
                    blocks[idx] = rock;
                    continue;
                }
                if (grotto && y < Sea && BlockType.IsSolid(blocks[idx]) && GrottoFloorGlows(sites, count, wx, y, wz, bump))
                {
                    blocks[idx] = OceanHabitatBlocks.GlowMoss;
                    continue;
                }
                if (strength > 0f && !plain && blocks[idx] == stone) blocks[idx] = BandRock(wx, y, wz, pale, stone);
            }
        }
    }

    /// <summary>
    /// Whether the sea cliff coast hollows cell (x, y, z) of a generated column (<paramref name="column"/>, index
    /// <paramref name="li"/>): the exact point twin of <see cref="Stamp"/>'s hollows, for the tree footing.
    /// </summary>
    internal static bool CarvesAt(int x, int y, int z, ColumnData column, int li)
    {
        var cliffs = column.SeaCliffs;
        if (cliffs is null || y < LowestY || y > column.Heights[li]) return false;
        Span<SeaCliffSite> sites = stackalloc SeaCliffSite[16];
        var count = SeaCliffSites.InBox(x, z, x, z, sites);
        var distance = cliffs.FaceDistance[li];
        var strength = cliffs.Strength[li];
        var lean = float.IsNaN(distance) ? 0f : Lean(sites, count, x, z, strength);
        return Cell(sites, count, x, y, z, column.Heights[li], strength, distance, lean, _bumpNoise.GetNoise(x, z))
               == SeaCliffCell.Hollow;
    }

    private static bool HasGrotto(Span<SeaCliffSite> sites, int count)
    {
        for (var k = 0; k < count; k++)
            if (sites[k].Kind == SeaCliffSiteKind.SeaCave) return true;
        return false;
    }

    /// <summary>
    /// Whether the solid floor cell (x, y, z), which no site hollows, glows: a grotto's water lies right over it at least
    /// <see cref="SeaCliffConfig.GlowFromMouth"/> in from the mouth, and the patch field passes there.
    /// </summary>
    internal static bool GrottoFloorGlows(Span<SeaCliffSite> sites, int count, int x, int y, int z, float bump)
    {
        if (y >= Sea) return false;
        for (var k = 0; k < count; k++)
        {
            var site = sites[k];
            if (site.Kind != SeaCliffSiteKind.SeaCave || site.Along(x, z) < SeaCliffConfig.GlowFromMouth) continue;
            if (_glowNoise.GetNoise(x, z) < SeaCliffConfig.GlowPatchThreshold) return false;
            if (SeaCliffSiteShapes.Cell(site, x, y + 1, z, Rough(x, y + 1, z), bump) == SeaCliffCell.Hollow) return true;
        }
        return false;
    }

    /// <summary>Whether the cliff hollows cell (x, y, z) of <paramref name="column"/> (index <paramref name="li"/>) or a
    /// cell up to <see cref="SeaCliffConfig.DressingClearance"/> from it along an axis: a cell in or open on the sea
    /// cliff's hollows (a cave pocket in an arch's roof, say), for the cave dressing to leave bare.</summary>
    internal static bool HollowsAtOrBeside(ColumnData column, int x, int y, int z, int li)
    {
        if (CarvesAt(x, y, z, column, li)) return true;
        int worldX0 = x - (li >> SizeShift), worldZ0 = z - (li & SizeMask);
        for (var d = 1; d <= SeaCliffConfig.DressingClearance; d++)
        {
            if (CarvesAt(x, y + d, z, column, li) || CarvesAt(x, y - d, z, column, li)
                || HollowAt(column, worldX0, worldZ0, x + d, y, z) || HollowAt(column, worldX0, worldZ0, x - d, y, z)
                || HollowAt(column, worldX0, worldZ0, x, y, z + d) || HollowAt(column, worldX0, worldZ0, x, y, z - d))
                return true;
        }
        return false;
    }

    // Whether a cell at or under the sea has the cliff's water beside it or over it (where water would run in)
    private static bool TouchesWater(ColumnData column, int worldX0, int worldZ0, int x, int y, int z) =>
        y <= Sea && (HollowAt(column, worldX0, worldZ0, x + 1, y, z) || HollowAt(column, worldX0, worldZ0, x - 1, y, z)
        || HollowAt(column, worldX0, worldZ0, x, y, z + 1) || HollowAt(column, worldX0, worldZ0, x, y, z - 1)
        || (y + 1 <= Sea && HollowAt(column, worldX0, worldZ0, x, y + 1, z)));

    // Whether the cliff hollows world cell (x, y, z) (into sea water at or under the sea), reading a neighbor chunk
    // column's data when the cell lies outside this one (whose first cell is at worldX0, worldZ0)
    private static bool HollowAt(ColumnData column, int worldX0, int worldZ0, int x, int y, int z)
    {
        int lx = x - worldX0, lz = z - worldZ0;
        if ((uint)lx >= Size || (uint)lz >= Size)
        {
            column = ColumnCache.Get(x >> SizeShift, z >> SizeShift);
            lx = x & SizeMask;
            lz = z & SizeMask;
        }
        return CarvesAt(x, y, z, column, (lx << SizeShift) | lz);
    }

    // The face carve first, then every site; a hollow wins over rock
    private static SeaCliffCell Cell(Span<SeaCliffSite> sites, int count, int x, int y, int z, int height,
        float strength, float distance, float lean, float bump)
    {
        var rough = float.NaN;
        if (FaceHollows(x, y, z, height, strength, distance, lean, ref rough)) return SeaCliffCell.Hollow;
        var result = SeaCliffCell.Keep;
        for (var k = 0; k < count; k++)
        {
            var site = sites[k];
            if (y > SeaCliffSiteShapes.HighestY(site) || y < SeaCliffSiteShapes.LowestY) continue;
            if (float.IsNaN(rough)) rough = Rough(x, y, z);
            var op = SeaCliffSiteShapes.Cell(site, x, y, z, rough, bump);
            if (op == SeaCliffCell.Hollow) return op;
            if (op == SeaCliffCell.Rock) result = op;
        }
        return result;
    }

    /// <summary>
    /// Whether the face hollows a land cell <paramref name="distance"/> blocks behind the face: the lean (most at the
    /// waterline, none at the top, easing back out under the water), the waterline notch and the grooves.
    /// </summary>
    private static bool FaceHollows(int x, int y, int z, int height, float strength, float distance, float lean,
        ref float rough)
    {
        if (float.IsNaN(distance) || distance < 0f || y > height || y < Sea - SeaCliffConfig.MaxCarveDepth) return false;
        var span = MathF.Max(height - Sea, 1f);
        var reach = y >= Sea
            ? lean * (height - y) / span
            : lean * MathF.Max(0f, 1f - (Sea - y) / 8f);
        var n = (y - Sea - 0.5f) / SeaCliffConfig.NotchSpread;
        reach += SeaCliffConfig.NotchDepth * strength * MathF.Exp(-n * n);
        if (distance >= reach + SeaCliffConfig.FaceRoughness * strength) return false;
        rough = Rough(x, y, z);
        reach += SeaCliffConfig.FaceRoughness * strength * rough * Math.Clamp((height - y) / 4f, 0f, 1f);
        return distance < reach;
    }

    // How far the face leans out at full height difference, by the coast's lean noise; a headland's sides lean only a
    // little, so the finger keeps its body and the arch its pillar
    private static float Lean(Span<SeaCliffSite> sites, int count, float x, float z, float strength)
    {
        var lean = SeaCliffConfig.MaxLean * strength * (0.5f + 0.5f * _leanNoise.GetNoise(x, z));
        for (var k = 0; k < count; k++)
        {
            if (sites[k].Kind != SeaCliffSiteKind.Arch) continue;
            var f = SeaCliffSites.HeadlandDistance(sites[k], x, z);
            if (f < SeaCliffConfig.HeadlandLeanReach)
                lean *= MathUtils.Lerp(SeaCliffConfig.HeadlandLeanShare, 1f, f / SeaCliffConfig.HeadlandLeanReach);
        }
        return lean;
    }

    // The wall roughness: a vertically stretched 3D noise, so the face shows grooves rather than blobs
    private static float Rough(float x, float y, float z) =>
        _roughNoise.GetNoise(x, y * SeaCliffConfig.FaceRoughVerticalScale, z);

    // The top of the rubble on a sea column close under the face (int.MinValue for none): boulders on the floor,
    // taller near the face, breaking the surface where the foot is shallow
    private static int RubbleTop(int height, float strength, float distance, float bump)
    {
        if (float.IsNaN(distance) || distance >= 0f || distance < -SeaCliffConfig.RubbleReach || height >= Sea)
            return int.MinValue;
        var pile = (bump - SeaCliffConfig.RubbleThreshold) / (1f - SeaCliffConfig.RubbleThreshold);
        if (pile <= 0f) return int.MinValue;
        var near = 1f + distance / SeaCliffConfig.RubbleReach;
        return Math.Min(height + (int)MathF.Round(pile * near * strength * 5f), Sea + 1);
    }

    // The pale rock in bands, one band in RockStoneBandEvery left as stone for the cliff strata to dress
    private static ushort BandRock(int x, int y, int z, ushort pale, ushort stone)
    {
        var warp = _leanNoise.GetNoise(x * 3.1f, z * 3.1f) * 2f;
        var band = (int)MathF.Floor((y + warp) / SeaCliffConfig.RockBandBlocks);
        return ((band % SeaCliffConfig.RockStoneBandEvery) + SeaCliffConfig.RockStoneBandEvery)
               % SeaCliffConfig.RockStoneBandEvery == 0 ? stone : pale;
    }
}
