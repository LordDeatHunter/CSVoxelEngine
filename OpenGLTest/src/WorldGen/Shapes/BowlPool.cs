using System;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// One pool of standing fluid dug into the ground, a pure value of its cell and the seed (a hot spring's water, a desert
/// oil pool): one bowl, or two overlapping, each a ragged <see cref="LobedOutline"/> round its own center with a
/// per-column rim jitter, carved into the ground like a sphere cut by the surface (a paraboloid, deepest at the center and
/// running out to the edge), and the one <see cref="Level"/> both share. Past the outline a bank rises
/// <see cref="BowlPoolShape.BankSlope"/> blocks per block for <see cref="BankWidth"/> blocks, cutting only ground standing
/// over it, so the carve never leaves a wall. <see cref="TryBuild"/> fits it to its ground; <see cref="ShapeColumn"/> is
/// what <see cref="TerrainGenerator.Compute"/> carves.
/// </summary>
public sealed class BowlPool
{
    private readonly BowlPoolShape _shape;
    private readonly Bowl _main;
    private readonly Bowl? _twin;

    /// <summary>The main bowl's center column.</summary>
    public int X => _main.X;

    /// <summary>The main bowl's center column.</summary>
    public int Z => _main.Z;

    /// <summary>The y of the pool's top fluid cell: level with the lowest ground round the fluid.</summary>
    public int Level { get; private set; }

    /// <summary>How far from (<see cref="X"/>, <see cref="Z"/>) the footprint (fluid and bank) can reach, in blocks:
    /// every column it shapes lies in that square.</summary>
    public int Reach { get; }

    /// <summary>The main bowl's nominal radius (the size the site rolled, or less where it shrank to fit).</summary>
    public float Radius => _main.Radius;

    /// <summary>Whether a second bowl overlaps the first.</summary>
    public bool Twin => _twin is not null;

    /// <summary>The hash the site was rolled from, for anything that dresses it.</summary>
    public ulong Hash { get; }

    /// <summary>How wide the bank round the fluid is, in blocks: wider round a bigger pool, so the bank's even rise can
    /// meet higher ground. It is also the most the footprint's ground may stand over the fluid.</summary>
    public int BankWidth { get; }

    /// <summary>The pool of <paramref name="hash"/> centered on (x, z), its main bowl <paramref name="radius"/> wide
    /// (its <see cref="BowlPoolShape.RolledRadius"/>, or less where the builder shrank it to fit the ground).</summary>
    internal BowlPool(int x, int z, ulong hash, float radius, in BowlPoolShape shape)
    {
        _shape = shape;
        Hash = hash;
        BankWidth = shape.BankWidth + (int)(radius * shape.BankPerRadius);
        _main = new Bowl(x, z, radius, new LobedOutline(hash, 4, shape.Lobing), shape);
        var far = _main.MaxRadius;
        if (SplitMix64.Unit(hash, 10) < shape.TwinChance)
        {
            var share = shape.TwinMinShare + shape.TwinShareSpan * SplitMix64.Unit(hash, 11);
            var offset = radius * (shape.TwinMinOffset + shape.TwinOffsetSpan * SplitMix64.Unit(hash, 12));
            var heading = SplitMix64.Unit(hash, 13) * MathF.Tau;
            var twinX = x + (int)MathF.Round(offset * MathF.Cos(heading));
            var twinZ = z + (int)MathF.Round(offset * MathF.Sin(heading));
            var twinRadius = MathF.Max(shape.MinRadius, radius * share);
            _twin = new Bowl(twinX, twinZ, twinRadius, new LobedOutline(hash, 14, shape.Lobing), shape);
            far = MathF.Max(far, MathF.Max(MathF.Abs(twinX - x), MathF.Abs(twinZ - z)) + _twin.Value.MaxRadius);
        }
        Reach = (int)MathF.Ceiling(far + shape.RimJitter + BankWidth) + 1;
    }

    /// <summary>
    /// The pool rolled at (x, z) from <paramref name="hash"/>, fitted to its ground: its rolled size first, then smaller
    /// ones (<see cref="BowlPoolShape.ShrinkStep"/> at a time) until a bowl's footprint holds no ground standing over the
    /// fluid by more than its bank is wide. Null when <paramref name="refused"/> turns a footprint down (whatever the size),
    /// when a footprint column is not dry land (<see cref="IsDryLand"/>), or when even the smallest bowl is too steep.
    /// The level is the lowest ground of the dry columns 4-adjacent to the fluid, so the surface meets the shore there and
    /// stands under it everywhere else: nothing spills and nothing hangs in the air. A pure function of its arguments.
    /// </summary>
    internal static BowlPool? TryBuild(int x, int z, ulong hash, in BowlPoolShape shape, Func<BowlPool, bool> refused)
    {
        for (var radius = shape.RolledRadius(hash); ; radius *= shape.ShrinkStep)
        {
            radius = MathF.Max(radius, shape.MinRadius);
            var site = new BowlPool(x, z, hash, radius, shape);
            if (refused(site)) return null;
            var fit = site.Fit();
            if (fit != Verdict.Steep)
                return fit == Verdict.Fits ? site : null;
            if (radius <= shape.MinRadius) return null;
        }
    }

    private enum Verdict
    {
        Fits,
        Steep,
        Refused,
    }

    // Whether the footprint is all dry land and no ground in it stands over the fluid by more than its bank can climb,
    // setting the level if so
    private Verdict Fit()
    {
        var lowRim = int.MaxValue;
        var high = int.MinValue;
        for (var cx = X - Reach; cx <= X + Reach; cx++)
        for (var cz = Z - Reach; cz <= Z + Reach; cz++)
        {
            if (!InFootprint(cx, cz)) continue;
            if (!IsDryLand(cx, cz)) return Verdict.Refused;
            var ground = (int)TerrainGenerator.LandHeight(cx, cz, out _, out _, out _, out _);
            high = Math.Max(high, ground);
            if (!IsFluid(cx, cz) && TouchesFluid(cx, cz))
                lowRim = Math.Min(lowRim, ground);
        }
        if (lowRim == int.MaxValue) return Verdict.Refused;
        // The fluid's top cell is level with the lowest rim's top cell, so the surface meets the shore there and stands
        // under it everywhere else (a rim never lower than the fluid, so nothing spills)
        if (high - lowRim > BankWidth) return Verdict.Steep;
        Level = lowRim;
        return Verdict.Fits;
    }

    /// <summary>Whether the column (x, z) is land no sea, lake, river, wetland pool or tarn reaches: a pool is carved after
    /// those, and its level must be the only fluid in its footprint.</summary>
    public static bool IsDryLand(int x, int z)
    {
        if (WildMassifs.TarnAt(x, z, out _, out _)) return false;
        var oceanWeight = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        var biome = BiomeClassifier.WeightsForOcean(x, z, oceanWeight, out _, out _, out _, out var swamp, out var mangrove);
        if (biome == Biome.Ocean || swamp > 0f || mangrove > 0f) return false;
        if (!WaterBodies.CanHoldSurfaceWater(biome)) return true;
        WaterBodies.SampleSurfaceWater(x, z, oceanWeight, out var lakeWeight, out _, out _, out var riverWeight,
            out _, out _, out var ravineGuard, out _);
        return lakeWeight <= 0f && riverWeight <= 0f && ravineGuard <= 0f;
    }

    /// <summary>Whether the column (x, z) lies in the footprint: the fluid or the bank round it.</summary>
    public bool InFootprint(int x, int z) => Past(x, z) < BankWidth;

    /// <summary>Whether the column (x, z) holds the pool's fluid: inside an outline.</summary>
    public bool IsFluid(int x, int z) => Past(x, z) < 0f;

    /// <summary>
    /// The column's carved height: inside an outline the bowl's floor (raising a dip and cutting a rise alike, so the
    /// fluid is never deeper than the bowl), on the bank the lower of the ground and the bank rising from the fluid's edge
    /// (the first dry column level with the surface, so the shore meets the fluid without a lip), elsewhere the ground
    /// unchanged. <paramref name="fluid"/> says the column floods to <see cref="Level"/>.
    /// </summary>
    public float ShapeColumn(int x, int z, float ground, out bool fluid)
    {
        var past = Past(x, z);
        fluid = past < 0f;
        if (fluid)
            return MathF.Min(MathF.Floor(Floor(x, z)), Level - 1);
        if (past >= BankWidth)
            return ground;
        // The bank reads the same jittered edge as the fluid, so no column next to it starts partway up it
        var bank = Level + MathF.Floor(_shape.BankSlope * past);
        // An outline's step past a corner can start a neighbor of the fluid two up the bank, which high ground then shows as
        // a wall round the shore. Dynamic only: a Legacy world's pools stay as they were
        if (bank > Level + 1 && WorldSeed.Profile == WorldGenProfile.Dynamic && TouchesFluid(x, z)) bank = Level + 1;
        return MathF.Min(ground, bank);
    }

    private bool TouchesFluid(int x, int z) =>
        IsFluid(x - 1, z) || IsFluid(x + 1, z) || IsFluid(x, z - 1) || IsFluid(x, z + 1);

    /// <summary>The bowl's floor height at a fluid column: <see cref="Level"/> less the deeper bowl's depth there.</summary>
    private float Floor(int x, int z)
    {
        var depth = _main.DepthAt(x, z);
        if (_twin is { } twin) depth = MathF.Max(depth, twin.DepthAt(x, z));
        return Level - depth;
    }

    /// <summary>How far, in blocks, the column lies past the nearer outline, its rim jitter included (negative
    /// inside).</summary>
    public float Past(int x, int z) =>
        SmoothPast(x, z) - 2f * _shape.RimJitter * LobedOutline.Jitter(x, z, _shape.RimSalt);

    // How far the column lies past the nearer lobed outline, without the jitter
    private float SmoothPast(int x, int z)
    {
        var past = _main.Past(x, z);
        if (_twin is { } twin) past = MathF.Min(past, twin.Past(x, z));
        return past;
    }

    // One bowl: its center, nominal radius, outline and depth
    private readonly struct Bowl
    {
        private readonly LobedOutline _outline;
        private readonly float _depth;
        private readonly float _lobing;

        internal Bowl(int x, int z, float radius, LobedOutline outline, in BowlPoolShape shape)
        {
            X = x;
            Z = z;
            Radius = radius;
            _outline = outline;
            _lobing = shape.Lobing;
            _depth = MathF.Min(shape.MaxDepth, shape.DepthBase + radius * shape.DepthPerRadius);
        }

        internal int X { get; }
        internal int Z { get; }
        internal float Radius { get; }

        /// <summary>The farthest the outline reaches from the center.</summary>
        internal float MaxRadius => Radius * (1f + _lobing);

        private float RimRadius(int x, int z) => Radius * _outline.Factor(x - X, z - Z);

        internal float Past(int x, int z) => Distance(x, z) - RimRadius(x, z);

        /// <summary>The bowl's depth at the column: the full depth at the center, falling as 1 - t^2 to none at the
        /// outline (t the column's share of the way out).</summary>
        internal float DepthAt(int x, int z)
        {
            var t = Distance(x, z) / MathF.Max(0.5f, RimRadius(x, z));
            return t >= 1f ? 0f : _depth * (1f - t * t);
        }

        private float Distance(int x, int z)
        {
            float dx = x - X, dz = z - Z;
            return MathF.Sqrt(dx * dx + dz * dz);
        }
    }
}
