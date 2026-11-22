using System;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The forms an ordinary sky island takes (<see cref="SkyIslandShape"/>): which one an island rolls, how high
/// and deep that form makes it, and the column rule of each. Every form lies inside the island's nominal disc,
/// its outline pulled inward by the fine outline noise and by a few broad lobes round its center, its top at
/// or above the base (at most <see cref="SkyIsland.Dome"/> plus the top detail over it) and its underside
/// below the base (at most <see cref="SkyIsland.Depth"/> plus a stalactite under it), so
/// <see cref="SkyIslands"/> rolls a base height that keeps any form in the band. Pure functions of position
/// and the seed.
/// </summary>
internal static class SkyIslandShapes
{
    /// <summary>Where the lobes of a <see cref="SkyIslandShape.Lobed"/> island stand and how wide they are,
    /// as shares of its radius: they sum to 1, so a lobe touches the nominal disc from inside.</summary>
    private const float LobeOffset = 0.42f, LobeRadius = 0.58f;

    /// <summary>The share of a mesa's radius its cliff and its slab's bevel take.</summary>
    private const float MesaCliffShare = 0.12f, MesaBevelShare = 0.3f;

    /// <summary>The cumulative shares of the shape roll, in <see cref="SkyIslandShape"/> order.</summary>
    private static readonly float[] ShapeShares = [0.22f, 0.38f, 0.52f, 0.64f, 0.76f, 0.9f, 1f];

    private static FastNoiseLite _lobeNoise;

    static SkyIslandShapes() => Reseed();

    /// <summary>Builds the noise from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed() => _lobeNoise = TerrainGenerator.MakeNoise(223, 1f);

    /// <summary>The shape an island of <paramref name="radius"/> takes for a 0..1 <paramref name="roll"/>.</summary>
    internal static SkyIslandShape Pick(float radius, float roll)
    {
        if (radius < SkyIslandConfig.IslandShapeMinRadius) return SkyIslandShape.Dome;

        var shape = 0;
        while (shape < ShapeShares.Length - 1 && roll >= ShapeShares[shape]) shape++;
        return (SkyIslandShape)shape;
    }

    /// <summary>How high the top of an island of this shape and radius stands over its base at most (the top
    /// detail aside) and how deep its underside hangs (stalactites aside), from two 0..1 rolls.</summary>
    internal static void Size(SkyIslandShape shape, float radius, float riseRoll, float depthRoll, out float dome,
        out float depth)
    {
        var plainDepth = MathUtils.Lerp(SkyIslandConfig.IslandMinDepthPerRadius, SkyIslandConfig.IslandMaxDepthPerRadius, depthRoll);
        dome = radius * shape switch
        {
            SkyIslandShape.Mesa => MathUtils.Lerp(SkyIslandConfig.MesaMinRisePerRadius, SkyIslandConfig.MesaMaxRisePerRadius, riseRoll),
            SkyIslandShape.Spire => MathUtils.Lerp(SkyIslandConfig.SpireMinRisePerRadius, SkyIslandConfig.SpireMaxRisePerRadius, riseRoll),
            SkyIslandShape.Crater => SkyIslandConfig.CraterRisePerRadius,
            SkyIslandShape.Terraced => SkyIslandConfig.TerraceRisePerRadius,
            _ => SkyIslandConfig.IslandDomePerRadius,
        };
        depth = radius * shape switch
        {
            // A slab and a ring are shallower than a cone of the same width
            SkyIslandShape.Mesa or SkyIslandShape.Crater => plainDepth * 0.65f,
            SkyIslandShape.Shard => MathUtils.Lerp(SkyIslandConfig.ShardMinDepthPerRadius, SkyIslandConfig.ShardMaxDepthPerRadius, depthRoll),
            _ => plainDepth,
        };
    }

    /// <summary>
    /// The cells of <paramref name="island"/> in column (x, z), inclusive world y: false outside its outline
    /// (and in a crater's hole). The top is at or above the island's base and the bottom below it, so every
    /// column is at least two cells thick.
    /// </summary>
    internal static bool TryGetColumn(in SkyIsland island, int x, int z, out int bottom, out int top)
    {
        bottom = 0;
        top = -1;
        var dx = x - island.CenterX;
        var dz = z - island.CenterZ;
        var d2 = dx * dx + dz * dz;
        if (d2 >= island.Radius * island.Radius) return false;

        var d = MathF.Sqrt(d2);
        var t = (island.Shape == SkyIslandShape.Lobed ? LobedDistance(island, dx, dz) : d) / OutlineAt(island, x, z, dx, dz, d);
        if (t >= 1f) return false;
        if (!TryGetProfile(island, t, out var rise, out var under, out var inward)) return false;

        var detail = 0.5f * (SkyIslands.TopNoise.GetNoise(x, z) + 1f);
        var lift = island.Dome * rise;
        if (island.Shape == SkyIslandShape.Terraced)
            lift = MathF.Floor(lift / SkyIslandConfig.IslandTerraceStep) * SkyIslandConfig.IslandTerraceStep;
        top = island.BaseY + (int)(lift + SkyIslandConfig.IslandTopDetail * detail * inward + 0.5f);

        var stalactite = SkyIslands.StalactiteNoise.GetNoise(x, z);
        var drip = stalactite > SkyIslandConfig.IslandStalactiteThreshold
            ? (stalactite - SkyIslandConfig.IslandStalactiteThreshold) / (1f - SkyIslandConfig.IslandStalactiteThreshold)
              * SkyIslandConfig.IslandStalactiteMax * MathF.Sqrt(inward)
            : 0f;
        bottom = island.BaseY - 1 - (int)(island.Depth * under + drip);
        return true;
    }

    /// <summary>The island's outline radius toward (x, z): its nominal radius pulled inward by the fine outline
    /// noise and by the broad lobes round its center, which a small island has less of.</summary>
    private static float OutlineAt(in SkyIsland island, int x, int z, float dx, float dz, float d)
    {
        var outline = TerrainSites.InwardWobble(island.Radius, SkyIslandConfig.IslandWobble, SkyIslands.OutlineNoise, x, z);
        var depth = SkyIslandConfig.IslandLobeDepth * MathUtils.Clamp01((island.Radius - SkyIslandConfig.IslandMinRadius)
            / (SkyIslandConfig.IslandShapeMinRadius - SkyIslandConfig.IslandMinRadius));
        if (d <= 0f) return outline;

        // The lobe noise read round a circle, at a place of the island's own
        var turn = SkyIslandConfig.IslandLobeTurns / d;
        var lobes = _lobeNoise.GetNoise(island.CenterX * 0.61f + dx * turn, island.CenterZ * 0.61f + dz * turn);
        return outline * (1f - depth * (0.5f + 0.5f * lobes));
    }

    /// <summary>The distance of a point from the nearest of a lobed island's three lobe centers, scaled so a
    /// lobe's rim reads as the island's radius.</summary>
    private static float LobedDistance(in SkyIsland island, float dx, float dz)
    {
        var nearest = float.MaxValue;
        for (var k = 0; k < 3; k++)
        {
            var angle = (island.Variant + k / 3f) * MathF.Tau;
            var lx = dx - MathF.Cos(angle) * island.Radius * LobeOffset;
            var lz = dz - MathF.Sin(angle) * island.Radius * LobeOffset;
            nearest = MathF.Min(nearest, MathF.Sqrt(lx * lx + lz * lz));
        }

        return nearest / LobeRadius;
    }

    /// <summary>
    /// The shape's profile at <paramref name="t"/> (0 at the center, 1 at the outline): the 0..1 share of its
    /// rise and of its depth there, and how far inward of its nearest edge the column lies (1 at its thickest),
    /// which scales the top detail and the stalactites. False in a crater's hole.
    /// </summary>
    private static bool TryGetProfile(in SkyIsland island, float t, out float rise, out float under, out float inward)
    {
        inward = 1f - t;
        rise = 1f - t * t;
        under = MathF.Pow(inward, SkyIslandConfig.IslandTaperExponent);
        switch (island.Shape)
        {
            case SkyIslandShape.Mesa:
                rise = MathUtils.Clamp01(inward / MesaCliffShare);
                under = MathF.Pow(MathUtils.Clamp01(inward / MesaBevelShare), 0.7f);
                return true;
            case SkyIslandShape.Spire:
                rise = 0.12f * rise + 0.88f * MathF.Pow(inward, 2.4f);
                return true;
            case SkyIslandShape.Shard:
                under = MathF.Pow(inward, 2.6f);
                return true;
            case SkyIslandShape.Crater:
                return TryGetCraterProfile(island.Variant, t, ref rise, ref under, ref inward);
            default:
                return true;
        }
    }

    /// <summary>A crater's profile: the lower half of the variants are a ring round a hole, the upper half a rim
    /// round a basin.</summary>
    private static bool TryGetCraterProfile(float variant, float t, ref float rise, ref float under, ref float inward)
    {
        var inner = 0.25f + 0.3f * variant;
        if (variant >= 0.5f)
        {
            // The basin: the top dips toward the middle, the underside stays the cone
            var s = t < inner ? t / inner : 1f - (t - inner) / (1f - inner);
            rise = t < inner ? 0.2f + 0.8f * s * s : 1f - (1f - s) * (1f - s);
            return true;
        }

        if (t < inner) return false;

        // The ring: its own little island in section, thickest midway between the hole and the outline
        var across = MathF.Abs(2f * (t - inner) / (1f - inner) - 1f);
        inward = 1f - across;
        rise = 1f - across * across;
        under = MathF.Pow(inward, SkyIslandConfig.IslandTaperExponent);
        return true;
    }
}
