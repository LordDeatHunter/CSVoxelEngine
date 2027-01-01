using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Passages;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Scorch;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The 2D world generation inputs for one chunk column, every array indexed by
/// (x &lt;&lt; Chunk.SizeShift) | z. Computed once per column (see ColumnCache.Get) and shared
/// by the whole vertical chunk stack and the far LOD, so 2D noise is never re-evaluated per chunk.
/// </summary>
public sealed class ColumnData
{
    /// <summary>Terrain height: the top solid block before caves, with ravines already cut in.</summary>
    public readonly int[] Heights;

    /// <summary>
    /// Blocks of dirt between the grass and the stone. Normal columns are always at least 1;
    /// <c>0</c> means a bare stone column — no dirt <em>and</em> no grass, so the top block is
    /// stone too. Deep ravine walls use this so they read as exposed rock instead of terraces.
    /// </summary>
    public readonly byte[] DirtDepth;

    /// <summary>0..1; where it rises above 0 caves may reach the surface.</summary>
    public readonly float[] EntranceWeight;

    /// <summary>Shift applied to the cave thresholds so some areas are riddled and others nearly solid.</summary>
    public readonly float[] CaveIntensity;

    /// <summary>The biome of each column, same (x, z) indexing as <see cref="Heights"/>; decides
    /// which surface materials <see cref="Chunk.GenerateBlockData"/> lays down.</summary>
    public readonly Biome[] Biomes;

    /// <summary>
    /// The column's terrain height with ravines NOT cut in: the water body's own bed. It decides
    /// whether the column is wet (see <see cref="TerrainGenerator.IsWaterColumn"/>), so a ravine
    /// that merely deepens an otherwise dry column can never create water — only a bed that
    /// already sits below sea level can. <see cref="Heights"/> is this minus the ravine cut.
    /// </summary>
    public readonly int[] Bed;

    /// <summary>
    /// The y each column's water rises to (<see cref="TerrainGenerator.WaterLevelAt"/>), or
    /// <see cref="TerrainGenerator.NoWater"/> where the column holds none. A lake carries its own
    /// level here, which is what lets a pond sit in the ground it was dug into instead of on sea
    /// level. Stored rather than re-derived so the fill, the freezing pass and the far LOD read it
    /// without evaluating 2D noise again.
    /// </summary>
    public readonly int[] WaterLevel;

    /// <summary>Per-column oasis mark: the column lies in an oasis disc, so the chunk fill and the
    /// far LOD wear grass on its surface even in the desert (see <see cref="OasisGenerator"/>).</summary>
    public readonly bool[] Oasis;

    /// <summary>Per-column lava mark: the column's surface fluid up to <see cref="WaterLevel"/> is lava, not water, because
    /// the lake it belongs to is centered in Charred land (<see cref="WaterBodies.SampleSurfaceWater"/>). The chunk fill
    /// floods it with lava and the mud stamp leaves the dirt beside it alone. All false for a supplied column.</summary>
    public readonly bool[] LavaPool;

    /// <summary>Per-column oil mark: the column's surface fluid up to <see cref="WaterLevel"/> is oil, not water, because it
    /// lies in a desert oil pool (<see cref="Desert.OilPools"/>). The chunk fill floods it with oil, and every feature that
    /// wants water (reeds, wading trees, aquatic spawns) reads it as dry. All false for a supplied column.</summary>
    public readonly bool[] OilPool;

    /// <summary>
    /// The highest level in <see cref="WaterLevel"/>, or <see cref="TerrainGenerator.NoWater"/> when
    /// this chunk column holds no water at all. A chunk whose floor is above it has no water to
    /// fill, freeze or mesh and can skip the work.
    /// </summary>
    public readonly int MaxWaterLevel;

    /// <summary>
    /// The <see cref="TerrainGenerator.Climate"/> warmth at the column's minimum corner, which is
    /// the biome-tint lattice point of this chunk column. Stored so the chunk mesher reads it
    /// instead of evaluating noise, and so the server can stream it (<see cref="ColumnTerrain"/>).
    /// </summary>
    public readonly float CornerWarmth;

    /// <summary>The <see cref="TerrainGenerator.Climate"/> wetness at the same corner as
    /// <see cref="CornerWarmth"/>.</summary>
    public readonly float CornerWetness;

    /// <summary>The sky frost weight (<see cref="SkyBiomeField.FrostWeight"/>) at the same corner as
    /// <see cref="CornerWarmth"/>: what the sky grass's tint reads there, stored and streamed like the climate.</summary>
    public readonly float CornerSkyFrost;

    /// <summary>
    /// The column's <see cref="TerrainGenerator.LandHeight"/>: the land before any water, ravine or site carve
    /// reshaped it. Only <see cref="TerrainGenerator.Compute"/> fills it (null on a supplied column); the scree
    /// slope test reads its neighbors' values here instead of evaluating the height noise again.
    /// </summary>
    public readonly float[]? Land;

    /// <summary>
    /// The funky terrain's cells (<see cref="FunkyTerrain"/>): null unless a column of this chunk column is funky.
    /// Its columns' <see cref="Heights"/> are already their real tops. Only <see cref="TerrainGenerator.Compute"/>
    /// fills it; a supplied column has none (its blocks come from elsewhere).
    /// </summary>
    internal readonly FunkyColumns? Funky;

    /// <summary>
    /// The Dynamic shore kind and coast land biome of each column (<see cref="CoastShores"/>): null when no column of this chunk column
    /// lies in the shore band, and on a Legacy or supplied column, whose ocean columns keep the plain sand shelf.
    /// Only <see cref="TerrainGenerator.Compute"/> fills it.
    /// </summary>
    public readonly ShoreColumn[]? Shore;

    /// <summary>The lowest y the surface reaches anywhere in this chunk column: <see cref="MinHeight"/>, or lower
    /// where a funky hollow opens under a column's top. A chunk wholly below it is buried.</summary>
    public int LowestSurfaceY => Math.Min(Funky is null ? MinHeight : Math.Min(MinHeight, Funky.LowestBase),
        SeaCliffs is null ? MinHeight : SeaCliffColumns.LowestHollow);

    /// <summary>
    /// The sea cliff coast's inputs for its carver (<see cref="SeaCliffColumns"/>): null unless the cliff coast or one of its
    /// sites reaches this chunk column. Only <see cref="TerrainGenerator.Compute"/> fills it; a supplied column has none.
    /// </summary>
    internal readonly SeaCliffColumns? SeaCliffs;

    /// <summary>
    /// The cover each column of the shattered scorchlands wears in place of the Charred province's own
    /// (<see cref="ScorchRelief"/>: a dune's ash, a glass scar's or a glassy crater's obsidian): null when no column of
    /// this chunk column has one. Only <see cref="TerrainGenerator.Compute"/> fills it; a supplied column has none.
    /// </summary>
    internal readonly ScorchSurface[]? Scorch;

    /// <summary>The y cave stamps (the dressing, glow mushrooms) measure their depth under: the column's height, or a
    /// funky column's band base, so the sunlit hollows under an overhang or an arch are never dressed as a cave.</summary>
    internal int UndergroundTop(int index) =>
        Funky is null || Funky.Solid[index] == UInt128.Zero ? Heights[index] : Math.Min(Heights[index], Funky.Base[index]);

    /// <summary>
    /// The y the carvers (the noise and worm caves) and the underground stamps (pools, lava, cave formations, the
    /// strata) measure their depth under: the column's height, or in a sealed column (a mega arch's, see
    /// <see cref="FunkyColumns.Sealed"/>) its band base, the ground the arch stands on, so no cave riddles a pillar
    /// or the roof and no pool or pocket of sand hangs in them.
    /// </summary>
    internal int CarveTop(int index) =>
        Funky?.Sealed is { } sealedColumns && sealedColumns[index] ? UndergroundTop(index) : Heights[index];

    /// <summary>Whether the column fill makes cell y of column <paramref name="index"/> solid, before any carver or
    /// stamp: at or under the height, except in a funky column's hollows. A stamp that cannot read a neighbor
    /// chunk's cells asks this instead of comparing with <see cref="Heights"/>.</summary>
    internal bool IsFilledSolid(int index, int y)
    {
        if (y > Heights[index]) return false;
        return Funky is null || Funky.Solid[index] == UInt128.Zero
               || FunkyColumns.IsSolid(Funky.Base[index], Funky.Solid[index], y);
    }

    /// <summary>Whether a column's top is a cliff prow's (<see cref="Prows.CliffProwColumns"/>).</summary>
    internal bool IsProw(int index) => Funky?.Cover?[index] is BandCover.Turf or BandCover.LayeredTurf;

    /// <summary>The biome whose ground the fill lays in a column: an oasis ring's grass (its stored biome stays the
    /// desert's, <see cref="OasisGenerator"/>), and under a cliff prow the ground's own.</summary>
    internal Biome GroundBiome(int index) => Oasis[index] ? Biome.Forest : Funky?.Ground?[index] ?? Biomes[index];

    /// <summary>The columns standing on a craggy range (<see cref="CraggyRanges"/>), whose rock faces wear its own
    /// bands (<see cref="CliffStrata"/>); null when none does. Only <see cref="TerrainGenerator.Compute(int, int)"/> fills
    /// it.</summary>
    internal readonly bool[]? Craggy;

    /// <summary>What the columns in alpine dress wear (<c>WorldGen/Alps</c>), <see cref="CraggySurface.Land"/> on every
    /// other: null when none is. Only <see cref="TerrainGenerator.Compute(int, int)"/> fills it.</summary>
    internal CraggySurface[]? Alpine { get; init; }

    /// <summary>The floors of the trails that cross this chunk column (<see cref="TrailPaving"/>), or null. Only
    /// <see cref="TerrainGenerator.Compute(int, int)"/> fills it.</summary>
    internal TrailRows? Trails { get; init; }

    /// <summary>What the mountain passages make of this chunk column's columns (<see cref="PassageColumns"/>), or null. Only
    /// <see cref="TerrainGenerator.Compute(int, int)"/> fills it.</summary>
    internal PassageCells? Passages { get; init; }

    /// <summary>What the dry towers make of this chunk column's columns (<see cref="DryTowerColumns"/>), or null. Only
    /// <see cref="TerrainGenerator.Compute(int, int)"/> fills it.</summary>
    internal DryTowerCells? DryTowers { get; init; }

    /// <summary>The mud shores and banks of the jungle's river country (<see cref="JungleRivers.GroundAt"/>): null when no
    /// column of this chunk column lies by one of its rivers. Only <see cref="TerrainGenerator.Compute(int, int)"/> fills
    /// it.</summary>
    internal RiverGround[]? RiverGround { get; init; }

    public readonly int MinHeight;
    public readonly int MaxHeight;

    /// <remarks>
    /// <paramref name="cornerWarmth"/> and <paramref name="cornerWetness"/> default to the
    /// temperate midpoint; that default is for hand-built test columns only, since
    /// <see cref="TerrainGenerator.Compute"/> always passes the real corner climate.
    /// </remarks>
    public ColumnData(int[] heights, byte[] dirtDepth, float[] entranceWeight, float[] caveIntensity,
        Biome[]? biomes = null, int[]? bed = null, int[]? waterLevel = null,
        float cornerWarmth = 0.5f, float cornerWetness = 0.5f, bool[]? oasis = null, bool[]? lavaPool = null,
        float[]? land = null, FunkyColumns? funky = null, ShoreColumn[]? shore = null,
        SeaCliffColumns? seaCliffs = null, ScorchSurface[]? scorch = null, float cornerSkyFrost = 0f,
        bool[]? oilPool = null, bool[]? craggy = null)
    {
        Heights = heights;
        DirtDepth = dirtDepth;
        EntranceWeight = entranceWeight;
        CaveIntensity = caveIntensity;
        Biomes = biomes ?? ForestBiomes(heights.Length);
        Bed = bed ?? heights;
        WaterLevel = waterLevel ?? NoWaterLevels(heights.Length);
        Oasis = oasis ?? new bool[heights.Length];
        LavaPool = lavaPool ?? new bool[heights.Length];
        OilPool = oilPool ?? new bool[heights.Length];
        Land = land;
        Funky = funky;
        Shore = shore;
        SeaCliffs = seaCliffs;
        Scorch = scorch;
        Craggy = craggy;
        CornerWarmth = cornerWarmth;
        CornerWetness = cornerWetness;
        CornerSkyFrost = cornerSkyFrost;

        var maxWater = TerrainGenerator.NoWater;
        foreach (var level in WaterLevel)
            if (level > maxWater) maxWater = level;
        MaxWaterLevel = maxWater;

        var min = int.MaxValue;
        var max = int.MinValue;
        foreach (var h in heights)
        {
            if (h < min) min = h;
            if (h > max) max = h;
        }

        MinHeight = min;
        MaxHeight = max;
    }

    private static int[] NoWaterLevels(int length)
    {
        var levels = new int[length];
        for (var i = 0; i < length; i++)
            levels[i] = TerrainGenerator.NoWater;
        return levels;
    }

    private static Biome[] ForestBiomes(int length)
    {
        var biomes = new Biome[length];
        for (var i = 0; i < length; i++)
            biomes[i] = Biome.Forest;
        return biomes;
    }
}
