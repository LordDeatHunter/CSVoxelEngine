using System;
using System.Threading;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// Craggy ranges (Dynamic worlds only): the common mountains of every non-desert land biome, large, elongated and
/// irregular. A range's body rises from its foot over a gentle apron, a steep broken wall, a wooded shoulder and a crest
/// wall (<see cref="Section"/>), its walls wandering up and down the flank or melting into an even slope, its crest line
/// bent and its skyline uneven. Slanting <see cref="CraggyLedge"/>s cut paths into the flanks and build them out into lips
/// (<see cref="Cut"/>); under a share of them the rock is hollowed out between ribs (<see cref="CraggyHollows"/>).
/// One candidate per <see cref="CraggyRangeConfig.CellBlocks"/> cell; the cached verdict reads the climate, the other
/// ranges' verdicts and <see cref="TerrainGenerator.WildFreeLandHeight"/>, which leaves this term out, so nothing recurses
/// through it. The range shrinks smoothly toward the sea, a desert, a wetland, the Charred province and a river's channel
/// (<see cref="Gate"/>), so a river keeps its own valley through it. The height this term gives a column already is the
/// column's real top, lips and hollow floors included; the hollows only ever remove rock under it. A pure function of
/// position and the seed, safe on any thread.
/// </summary>
internal static class CraggyRanges
{
    private static FastNoiseLite _warpNoise = null!;
    private static FastNoiseLite _formNoise = null!;
    private static FastNoiseLite _ribNoise = null!;
    private static FastNoiseLite _ledgeNoise = null!;

    private static readonly GenerationalCache<(int X, int Z), CraggyRangeSite?> Cache =
        new(CraggyRangeConfig.CacheCapacity, CraggyRangeConfig.CacheGenerations);

    private static readonly GenerationalCache<(int X, int Z), CraggyRangeSite?> Spots =
        new(CraggyRangeConfig.CacheCapacity, CraggyRangeConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), CraggyRangeSite?> FindSpotFor = CraggyRangeVerdict.Build;
    private static readonly Func<(int X, int Z), CraggyRangeSite?> SettleSiteFor = static cell =>
        SpotAt(cell.X, cell.Z) is { } spot && !TrailRanges.TakesPlaceOf(spot) ? spot : null;

    /// <summary>The farthest a column of any range can lie from its middle.</summary>
    internal static readonly float MaxReach =
        CraggyRangeSite.ReachOf(CraggyRangeConfig.MaxHalfLength, CraggyRangeConfig.MaxWidth);

    internal static bool Active => WorldSeed.Profile == WorldGenProfile.Dynamic && CraggyRangeConfig.Enabled > 0f;

    static CraggyRanges() => Reseed();

    /// <summary>Builds the noise channels from the current seed; <see cref="WorldSeed.Apply(int, WorldGenProfile)"/> runs it between worlds.</summary>
    internal static void Reseed()
    {
        _warpNoise = TerrainNoise.MakeNoise(CraggyRangeConfig.WarpSeedOffset, CraggyRangeConfig.WarpFrequency, octaves: 3);
        _formNoise = TerrainNoise.MakeNoise(CraggyRangeConfig.FormSeedOffset, CraggyRangeConfig.FormFrequency, octaves: 2);
        _ribNoise = TerrainNoise.MakeNoise(CraggyRangeConfig.RibSeedOffset, CraggyRangeConfig.RibFrequency);
        _ledgeNoise = TerrainNoise.MakeNoise(CraggyRangeConfig.LedgeSeedOffset, 1f);
    }

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        Cache.Clear();
        Spots.Clear();
        Interlocked.Increment(ref _epoch);
    }

    // A thread's last window of WindowCells x WindowCells verdicts, stamped with the cache epoch (see RockTowers)
    private const int WindowCells = 3;
    private static int _epoch;
    [ThreadStatic] private static CraggyRangeSite?[]? _window;
    [ThreadStatic] private static int _windowX;
    [ThreadStatic] private static int _windowZ;
    [ThreadStatic] private static int _windowEpoch;

    private static CraggyRangeSite?[] Window(int minX, int minZ, int maxX, int maxZ)
    {
        var window = _window ??= new CraggyRangeSite?[WindowCells * WindowCells];
        var epoch = Volatile.Read(ref _epoch);
        if (_windowEpoch == epoch && minX >= _windowX && minZ >= _windowZ
            && maxX < _windowX + WindowCells && maxZ < _windowZ + WindowCells)
            return window;
        _windowX = minX;
        _windowZ = minZ;
        _windowEpoch = epoch;
        for (var i = 0; i < WindowCells; i++)
        for (var j = 0; j < WindowCells; j++)
            window[i * WindowCells + j] = SiteAt(minX + i, minZ + j);
        return window;
    }

    /// <summary>The cached verdict of cell (gx, gz): its range, or null.</summary>
    internal static CraggyRangeSite? SiteAt(int gx, int gz) => Cache.GetOrAdd((gx, gz), SettleSiteFor);

    // The range cell (gx, gz) would hold if no great range (TrailRanges) took its place
    private static CraggyRangeSite? SpotAt(int gx, int gz) => Spots.GetOrAdd((gx, gz), FindSpotFor);

    /// <summary>The range's effect on column (x, z); the identity (default) off every range and in a Legacy world. Where two
    /// ranges run into each other the higher one owns the column.</summary>
    internal static CraggyColumn Sample(float x, float z, in CraggyClimate climate)
    {
        if (!Active) return default;
        TerrainSites.CellRange(x, CraggyRangeConfig.CellBlocks, MaxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, CraggyRangeConfig.CellBlocks, MaxReach, out var minZ, out var maxZ);
        var window = Window(minX, minZ, maxX, maxZ);
        var best = default(CraggyColumn);
        var gate = -1f;
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (window[(gx - _windowX) * WindowCells + gz - _windowZ] is not { } site || !InReach(site, x, z)) continue;
            var spot = Locate(site, x, z);
            if (spot.Climb <= 0f) continue;
            if (gate < 0f) gate = Gate(x, z, climate);
            if (gate <= 0f) return default;
            var column = Evaluate(site, spot, x, z, gate);
            if (!column.Exists) continue;
            // Two bodies meeting: the hollows of the higher one stay shut, so neither opens into the other's rock
            if (!best.Exists) best = column;
            else best = (column.Target > best.Target ? column : best) with { Hollow = false };
        }
        return best;
    }

    /// <summary>
    /// The cells (bit k at <paramref name="bandBase"/> + k) the hollows take out of column (x, z) of
    /// <paramref name="height"/>, and the row under the lowest of them; 0 where the column's rock is whole. Asked only for a
    /// column whose <see cref="CraggyColumn.Hollow"/> is set.
    /// </summary>
    internal static UInt128 HollowCells(float x, float z, float gate, int height, out int bandBase)
    {
        bandBase = height;
        TerrainSites.CellRange(x, CraggyRangeConfig.CellBlocks, MaxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, CraggyRangeConfig.CellBlocks, MaxReach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (SiteAt(gx, gz) is not { } site || !InReach(site, x, z)) continue;
            var spot = Locate(site, x, z);
            if (spot.Climb <= 0f) continue;
            var flank = FlankOf(site, spot, x, z, gate);
            return CraggyHollows.CellsOf(site, spot, flank, site.BaseAt(spot.Along), height, out bandBase);
        }
        return UInt128.Zero;
    }

    /// <summary>
    /// Whether a range's body, unshrunk by its gate, runs within <paramref name="distance"/> of (x, z): the gate that keeps
    /// another land form or a lake off a range. Reads only the verdicts, which never read a height with this term in it, so
    /// any height term's or lake's verdict may ask it. False in a Legacy world and with the switch off.
    /// </summary>
    internal static bool IsNear(float x, float z, float distance) => IsNear(x, z, distance, settled: true);

    /// <summary><see cref="IsNear(float, float, float)"/> over every range that could stand, one that gives its place to a
    /// great range as well: what the great ranges' own verdict asks.</summary>
    internal static bool IsSpotNear(float x, float z, float distance) => IsNear(x, z, distance, settled: false);

    private static bool IsNear(float x, float z, float distance, bool settled)
    {
        if (!Active) return false;
        TerrainSites.CellRange(x, CraggyRangeConfig.CellBlocks, MaxReach + distance, out var minX, out var maxX);
        TerrainSites.CellRange(z, CraggyRangeConfig.CellBlocks, MaxReach + distance, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if ((settled ? SiteAt(gx, gz) : SpotAt(gx, gz)) is { } site && IsNear(site, x, z, distance)) return true;
        }
        return false;
    }

    /// <summary>Whether one range's body, unshrunk by its gate, runs within <paramref name="distance"/> of (x, z).</summary>
    internal static bool IsNear(CraggyRangeSite site, float x, float z, float distance)
    {
        var dx = x - site.X;
        var dz = z - site.Z;
        var cull = site.Reach + distance;
        if (dx * dx + dz * dz >= cull * cull) return false;
        var spot = Locate(site, x, z);
        return -spot.Climb * spot.Width < distance;
    }

    private static bool InReach(CraggyRangeSite site, float x, float z)
    {
        var dx = x - site.X;
        var dz = z - site.Z;
        return dx * dx + dz * dz <= site.Reach * site.Reach;
    }

    /// <summary>Where column (x, z) lies on a body whose outline the warp noise makes ragged.</summary>
    internal static CraggySpot Locate(CraggyRangeSite site, float x, float z) => site.Locate(
        x + CraggyRangeConfig.WarpBlocks * _warpNoise.GetNoise(x, z),
        z + CraggyRangeConfig.WarpBlocks * _warpNoise.GetNoise(x + 5003f, z - 5003f));

    /// <summary>0..1 share of a range's climb column (x, z) keeps: it narrows to nothing before the sea, a desert, a
    /// wetland, the Charred province, the jungle's river country and a river's channel, so each keeps its own land.</summary>
    internal static float Gate(float x, float z, in CraggyClimate climate)
    {
        var gate = ClimateGate(x, z, climate);
        return gate <= 0f ? 0f : gate * WaterBodies.RiverClearance(x, z);
    }

    /// <summary><see cref="Gate"/> but for the rivers.</summary>
    internal static float ClimateGate(float x, float z, in CraggyClimate climate)
    {
        if (climate.Biome is Biome.Charred or Biome.Ocean) return 0f;
        var gate = (1f - MathUtils.SmoothStep(0f, 0.2f, climate.Ocean))
                   * (1f - MathUtils.SmoothStep(0f, 0.35f, climate.Desert))
                   * (1f - MathUtils.SmoothStep(0f, 0.3f, climate.Wetland));
        if (gate <= 0f) return 0f;
        gate *= 1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.VolcanicClassifyThreshold * 0.8f,
            BiomeClassifier.VolcanicProvince(x, z, climate.Ocean));
        return gate * TerrainRelief.DynamicSpawnClear(x, z) * JungleRivers.ReliefKept(x, z);
    }

    /// <summary>The smooth flank at a column: its rise over the base, its slope (blocks per block), the form noise that
    /// shaped it and how far the ledges wander off their slant there.</summary>
    internal readonly record struct Flank(float Rise, float Slope, float Form, float Wander);

    internal static Flank FlankOf(CraggyRangeSite site, in CraggySpot spot, float x, float z, float gate)
    {
        var form = _formNoise.GetNoise(x, z);
        var even = EvenAt(site, spot, x, z);
        var climb = MathF.Min(spot.Climb, 1f) * gate;
        var crest = site.CrestAt(spot.Along);
        var step = 2f / spot.Width;
        var rise = crest * Section(climb, form, even);
        var slope = crest * (Section(climb + step, form, even) - Section(climb - step, form, even)) / (2f * step * spot.Width);
        var wander = CraggyRangeConfig.LedgeWander * _ledgeNoise.GetNoise(x * CraggyRangeConfig.LedgeWanderFrequency,
            z * CraggyRangeConfig.LedgeWanderFrequency);
        return new Flank(rise, MathF.Max(slope, 0.2f), form, wander);
    }

    /// <summary>The smooth flank's rise alone at (x, z), ungated, with the <paramref name="spot"/> it was read at: what a
    /// trail is laid out on.</summary>
    internal static float SmoothRise(CraggyRangeSite site, float x, float z, out CraggySpot spot)
    {
        spot = Locate(site, x, z);
        if (spot.Climb <= 0f) return 0f;
        return site.CrestAt(spot.Along) * Section(MathF.Min(spot.Climb, 1f), _formNoise.GetNoise(x, z), EvenAt(site, spot, x, z));
    }

    // How far the flank's walls melt into an even slope at (x, z)
    private static float EvenAt(CraggyRangeSite site, in CraggySpot spot, float x, float z)
    {
        var even = CraggyRangeConfig.MaxEvenShare * MathUtils.SmoothStep(0.05f, 0.5f, _formNoise.GetNoise(x - 9001f, z + 9001f));
        // A meadow's ramp is even all over, and runs out round the range's ends
        return site.MeadowSide == spot.Side ? MathUtils.Lerp(even, MathF.Max(even, AlpineConfig.MeadowEven), spot.Facing) : even;
    }

    /// <summary>
    /// The share of the crest's rise at <paramref name="climb"/> (0 foot, 1 crest line): a gentle apron, a wall, a
    /// shoulder, a crest wall and the crest, the two walls moved along the flank by <paramref name="form"/> (-1..1) and
    /// melted into an even slope by <paramref name="even"/>. Rises from 0 to 1 and never falls.
    /// </summary>
    internal static float Section(float climb, float form, float even)
    {
        if (climb <= 0f) return 0f;
        if (climb >= 1f) return 1f;
        var shift = CraggyRangeConfig.WallShift * form;
        var apron = CraggyRangeConfig.ApronEnd + shift;
        var wall = CraggyRangeConfig.WallEnd + shift;
        // The upper wall moves the other way, so the shoulder between them swells into a bench or closes to a notch
        var shoulder = CraggyRangeConfig.ShoulderEnd - shift;
        var crest = CraggyRangeConfig.CrestWallEnd - shift;
        var walls = climb < apron ? Between(0f, apron, 0f, CraggyRangeConfig.ApronRise, climb)
            : climb < wall ? Between(apron, wall, CraggyRangeConfig.ApronRise, CraggyRangeConfig.WallRise, climb)
            : climb < shoulder ? Between(wall, shoulder, CraggyRangeConfig.WallRise, CraggyRangeConfig.ShoulderRise, climb)
            : climb < crest ? Between(shoulder, crest, CraggyRangeConfig.ShoulderRise, CraggyRangeConfig.CrestWallRise, climb)
            : Between(crest, 1f, CraggyRangeConfig.CrestWallRise, 1f, climb);
        return MathUtils.LerpUnclamped(walls, climb, even);
    }

    private static float Between(float from, float to, float low, float high, float at) =>
        MathUtils.LerpUnclamped(low, high, (at - from) / (to - from));

    private static CraggyColumn Evaluate(CraggyRangeSite site, in CraggySpot spot, float x, float z, float gate)
    {
        var flank = FlankOf(site, spot, x, z, gate);
        if (flank.Rise <= 0f) return default;
        var fade = MathUtils.SmoothStep(0f, CraggyRangeConfig.FootFadeRise, flank.Rise);
        var rise = Dress(site, spot, flank, CraggyRangeConfig.RibBlocks, out var flat, out var rib);

        var baseHeight = site.BaseAt(spot.Along);
        var hollow = false;
        if (spot.Facing >= 1f && fade >= 1f)
            hollow = CraggyHollows.Shape(site, spot, flank, baseHeight, ref rise, ref flat);

        return new CraggyColumn(baseHeight + rise, fade, SurfaceOf(flank, fade, flat, rib), flat >= 1f, hollow, gate);
    }

    /// <summary>What a column of the flank wears, given how far it lies on a path (<paramref name="flat"/>) and in a rib's
    /// shadow (<paramref name="rib"/>).</summary>
    internal static CraggySurface SurfaceOf(in Flank flank, float fade, float flat, float rib)
    {
        var bareSlope = CraggyRangeConfig.BareSlope + CraggyRangeConfig.BareSlopeVariation * flank.Form;
        return fade < 1f ? CraggySurface.Land
            : flat >= 1f ? rib > 0.45f ? CraggySurface.Bare : CraggySurface.Green
            : flat > 0f || flank.Slope > bareSlope ? CraggySurface.Bare
            : CraggySurface.Green;
    }

    /// <summary>The smooth flank's rise with its ledges cut in and its ribs, <paramref name="ribBlocks"/> deep, stood on its
    /// walls; <paramref name="flat"/> is 1 on a ledge, easing to 0.</summary>
    internal static float Dress(CraggyRangeSite site, in CraggySpot spot, in Flank flank, float ribBlocks, out float flat,
        out float rib)
    {
        var rise = flank.Rise;
        flat = 0f;
        for (var k = 0; k < site.Ledges.Length; k++)
        {
            var path = PathAt(site, spot, flank, k, rise);
            if (path.Width <= 0f) continue;
            rise = Cut(rise, path, out var onPath);
            flat = MathF.Max(flat, onPath);
        }

        // The ribs stand on the walls and leave the paths alone
        rib = _ribNoise.GetNoise(spot.Contour + 400f * spot.Side, flank.Rise * 0.18f);
        var steep = MathUtils.SmoothStep(0.5f, 1.4f, flank.Slope);
        rise += ribBlocks * MathF.Min(flank.Slope, 2.5f) * (1f - 2f * MathF.Abs(rib) - 0.35f)
                * steep * (1f - flat) * spot.Facing * MathUtils.SmoothStep(6f, 18f, flank.Rise);
        return MathF.Max(rise, 0f);
    }

    /// <summary>Teeth along a crest line, -1..1 at <paramref name="along"/>.</summary>
    internal static float TeethAt(float along, float phase) => 1f - 2f * MathF.Abs(_ribNoise.GetNoise(along * 0.55f, phase));

    /// <summary>One ledge at one column, in blocks of rise: the path's level, how far under and over it the flank is brought
    /// onto the path, and how far the lip below and the wall above take to come back to the flank.</summary>
    internal readonly record struct Path(float Level, float Width, float Under, float Over, float Lip, float Wall);

    /// <summary>Ledge <paramref name="k"/> of the range at a column whose surface has come to <paramref name="rise"/>; a
    /// width of 0 where the ledge has ended or runs elsewhere.</summary>
    internal static Path PathAt(CraggyRangeSite site, in CraggySpot spot, in Flank flank, int k, float rise)
    {
        var ledge = site.Ledges[k];
        var level = ledge.RiseAt(spot.Along) + flank.Wander;
        if (level < CraggyRangeConfig.LedgeMinRise) return default;
        var slope = MathF.Min(flank.Slope, 3.2f);
        var reach = (0.5f * CraggyRangeConfig.LedgeMaxWidth + 2f) * slope + 3f;
        if (MathF.Abs(rise - level) > reach) return default;
        var run = MathUtils.SmoothStep(CraggyRangeConfig.LedgeRunStart, CraggyRangeConfig.LedgeRunEnd,
            _ledgeNoise.GetNoise(spot.Contour * CraggyRangeConfig.LedgeRunFrequency, 31.7f * k + 7.3f * spot.Side + 100f));
        run *= spot.Facing;
        if (run <= 0f) return default;
        var width = ledge.Width * run;
        var half = 0.5f * width * slope;
        return new Path(level, width, half, half, slope + 1f, 1.4f * slope + 1f);
    }

    /// <summary>
    /// <paramref name="rise"/> brought onto a ledge: the path itself within its width (built out below into a lip, cut back
    /// above into a wall), then back to the flank over the lip's and the wall's height. Continuous and never falling as the
    /// flank climbs, and the flank itself off the ledge. <paramref name="onPath"/> is 1 on the path, easing to 0.
    /// </summary>
    internal static float Cut(float rise, in Path path, out float onPath)
    {
        var over = rise - path.Level;
        onPath = 0f;
        if (over <= -path.Under - path.Lip || over >= path.Over + path.Wall) return rise;
        if (over < -path.Under)
        {
            var t = (over + path.Under + path.Lip) / path.Lip;
            onPath = t * 0.99f;
            return path.Level - (1f - t) * (path.Under + path.Lip);
        }
        if (over > path.Over)
        {
            var t = (over - path.Over) / path.Wall;
            onPath = (1f - t) * 0.99f;
            return path.Level + t * (path.Over + path.Wall);
        }
        onPath = 1f;
        return path.Level;
    }
}
