using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// One hot spring, a pure value of its cell and the seed: one bowl, or two overlapping, each a ragged
/// <see cref="LobedOutline"/> round its own center with a per-column rim jitter, carved into the ground like a sphere
/// cut by the surface (a paraboloid, deepest at the center and running out to the water's edge), and the one water
/// <see cref="Level"/> both share. Past the outline a bank rises <see cref="WorldFeatureConfig.SpringBankSlope"/> blocks
/// per block for <see cref="BankWidth"/> blocks, cutting only ground standing over it, so the
/// carve never leaves a wall. <see cref="HotSpringGenerator"/> builds and caches it; <see cref="ShapeColumn"/> is what
/// <see cref="TerrainGenerator.Compute"/> carves.
/// </summary>
public sealed class HotSpringSite
{
    private const int RimSalt = 0x5F1E;

    private readonly Bowl _main;
    private readonly Bowl? _twin;

    /// <summary>The main bowl's center column.</summary>
    public int X => _main.X;

    /// <summary>The main bowl's center column.</summary>
    public int Z => _main.Z;

    /// <summary>The y of the spring's top water cell: one under the lowest ground round the water.</summary>
    public int Level { get; private set; }

    /// <summary>How far from (<see cref="X"/>, <see cref="Z"/>) the footprint (water and bank) can reach, in blocks:
    /// every column it shapes lies in that square.</summary>
    public int Reach { get; }

    /// <summary>The main bowl's nominal radius (the size the site rolled).</summary>
    public float Radius => _main.Radius;

    /// <summary>Whether a second bowl overlaps the first.</summary>
    public bool Twin => _twin is not null;

    /// <summary>How wide the bank round the water is, in blocks: wider round a bigger spring, so the bank's even rise
    /// can meet higher ground. It is also the most the footprint's ground may stand over the water.</summary>
    public int BankWidth { get; }

    /// <summary>The nominal radius a site of <paramref name="hash"/> rolls, before any shrinking: most springs small,
    /// a few wide.</summary>
    internal static float RolledRadius(ulong hash) =>
        WorldFeatureConfig.SpringMinRadius + (WorldFeatureConfig.SpringMaxRadius - WorldFeatureConfig.SpringMinRadius)
        * MathF.Pow(SplitMix64.Unit(hash, 3), WorldFeatureConfig.SpringSizeSkew);

    /// <summary>The spring of <paramref name="hash"/> centered on (x, z), its main bowl <paramref name="radius"/> wide
    /// (its <see cref="RolledRadius"/>, or less where the builder shrank it to fit the ground).</summary>
    internal HotSpringSite(int x, int z, ulong hash, float radius)
    {
        BankWidth = WorldFeatureConfig.SpringBankWidth + (int)(radius * WorldFeatureConfig.SpringBankPerRadius);
        _main = new Bowl(x, z, radius, new LobedOutline(hash, 4, WorldFeatureConfig.SpringLobing));
        var far = _main.MaxRadius;
        if (SplitMix64.Unit(hash, 10) < WorldFeatureConfig.SpringTwinChance)
        {
            var share = WorldFeatureConfig.SpringTwinMinShare + WorldFeatureConfig.SpringTwinShareSpan * SplitMix64.Unit(hash, 11);
            var offset = radius * (WorldFeatureConfig.SpringTwinMinOffset
                                   + WorldFeatureConfig.SpringTwinOffsetSpan * SplitMix64.Unit(hash, 12));
            var heading = SplitMix64.Unit(hash, 13) * MathF.Tau;
            var twinX = x + (int)MathF.Round(offset * MathF.Cos(heading));
            var twinZ = z + (int)MathF.Round(offset * MathF.Sin(heading));
            var twinRadius = MathF.Max(WorldFeatureConfig.SpringMinRadius, radius * share);
            _twin = new Bowl(twinX, twinZ, twinRadius, new LobedOutline(hash, 14, WorldFeatureConfig.SpringLobing));
            far = MathF.Max(far, MathF.Max(MathF.Abs(twinX - x), MathF.Abs(twinZ - z)) + _twin.Value.MaxRadius);
        }
        Reach = (int)MathF.Ceiling(far + WorldFeatureConfig.SpringRimJitter + BankWidth) + 1;
    }

    /// <summary>Sets the water level once the builder has measured the ground round the outline.</summary>
    internal void SetLevel(int level) => Level = level;

    /// <summary>Whether the column (x, z) lies in the footprint: the water or the bank round it.</summary>
    public bool InFootprint(int x, int z) => Past(x, z) < BankWidth;

    /// <summary>Whether the column (x, z) holds the spring's water: inside an outline.</summary>
    public bool IsWater(int x, int z) => Past(x, z) < 0f;

    /// <summary>
    /// The column's carved height: inside an outline the bowl's floor (raising a dip and cutting a rise alike, so the
    /// water is never deeper than the bowl), on the bank the lower of the ground and the bank rising from the water's
    /// edge (the first dry column level with the water's surface, so the shore meets the water without a lip), elsewhere
    /// the ground unchanged. <paramref name="water"/> says the column floods to <see cref="Level"/>.
    /// </summary>
    public float ShapeColumn(int x, int z, float ground, out bool water)
    {
        var past = Past(x, z);
        water = past < 0f;
        if (water)
            return MathF.Min(MathF.Floor(Floor(x, z)), Level - 1);
        if (past >= BankWidth)
            return ground;
        // The bank reads the same jittered edge as the water, so no column next to the water starts partway up it
        return MathF.Min(ground, Level + MathF.Floor(WorldFeatureConfig.SpringBankSlope * past));
    }

    /// <summary>The bowl's floor height at a water column: <see cref="Level"/> less the deeper bowl's depth there.</summary>
    private float Floor(int x, int z)
    {
        var depth = _main.DepthAt(x, z);
        if (_twin is { } twin) depth = MathF.Max(depth, twin.DepthAt(x, z));
        return Level - depth;
    }

    /// <summary>How far, in blocks, the column lies past the nearer outline, its rim jitter included (negative
    /// inside).</summary>
    internal float Past(int x, int z) =>
        SmoothPast(x, z) - 2f * WorldFeatureConfig.SpringRimJitter * LobedOutline.Jitter(x, z, RimSalt);

    // How far the column lies past the nearer lobed outline, without the jitter
    private float SmoothPast(int x, int z)
    {
        var past = _main.Past(x, z);
        if (_twin is { } twin) past = MathF.Min(past, twin.Past(x, z));
        return past;
    }

    // One bowl: its center, nominal radius, outline and depth
    private readonly struct Bowl(int x, int z, float radius, LobedOutline outline)
    {
        internal int X { get; } = x;
        internal int Z { get; } = z;
        internal float Radius { get; } = radius;

        private readonly float _depth = MathF.Min(WorldFeatureConfig.SpringMaxDepth,
            WorldFeatureConfig.SpringDepthBase + radius * WorldFeatureConfig.SpringDepthPerRadius);

        /// <summary>The farthest the outline reaches from the center.</summary>
        internal float MaxRadius => Radius * (1f + WorldFeatureConfig.SpringLobing);

        private float RimRadius(int x, int z) => Radius * outline.Factor(x - X, z - Z);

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
