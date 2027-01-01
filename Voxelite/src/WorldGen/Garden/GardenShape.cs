using System;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// The land a garden brings along: a round plate of its own, thick enough to hold the lower floors, and the hill on it.
/// <see cref="ShapeColumn"/> is the one rule <see cref="SkyLandmasses.TryGetColumn"/> puts over a landmass's own columns,
/// so the stamp, the point queries, the flora, the trees and the far LOD all see the garden's land; a landmass with no
/// garden never asks it. Inside the rim the plate is whole (no rift, no missing plate); it eases into the natural plate it
/// stands on, and keeps an open rift from any other.
/// <para>
/// Hill and keel never lie under their least, so <see cref="LeastHillRows"/> and
/// <see cref="GardenConfig.KeelDepth"/> are what is there whatever the seed: the dungeon is laid under those.
/// </para>
/// </summary>
internal static class GardenShape
{
    // Half the width of the level dell before the mouth, and where the slopes beside it stand at their full height
    private const float DellHalf = 9f;
    private const float DellWide = 27f;

    /// <summary>The farthest column from the middle the garden shapes.</summary>
    internal const int Reach = (int)(GardenConfig.RimMinBlocks + GardenConfig.RimWobbleBlocks + GardenConfig.RiftBlocks) + 1;

    /// <summary>The radius of the volume the garden's lock covers: every shell cell lies inside it.</summary>
    internal const int VolumeRadius = 54;

    /// <summary>The most rows the garden fills over and under its ground.</summary>
    internal const int MaxUp = GardenConfig.HillMaxRows;
    internal const int MaxDown = (int)(GardenConfig.KeelDepth + GardenConfig.KeelNoiseRows + SkyIslandConfig.IslandStalactiteMax)
                                 + SkyIslandConfig.SkyVineMaxLength + 2;

    // Offsets into the shared noises, so the hill does not repeat the land round it
    private const float FoldOffset = 3041f;
    private const float FootOffset = 1777f;
    private const float KeelOffset = 6143f;

    /// <summary>The least rows of the hill over the ground <paramref name="distance"/> from its middle, whatever the seed.
    /// Falls with the distance.</summary>
    internal static float LeastHillRows(float distance) =>
        distance >= GardenConfig.HillRadius ? 0f
            : MathF.Floor(Math.Min(GardenConfig.HillCoverRows,
                GardenConfig.HillHeight * (1f - MathF.Pow(distance / GardenConfig.HillRadius, GardenConfig.HillExponent))));

    /// <summary>Whether a disc of <paramref name="radius"/> round (<paramref name="x"/>, <paramref name="z"/>) meets the
    /// garden's land.</summary>
    internal static bool IsUnder(GardenSite site, float x, float z, float radius)
    {
        var dx = x - site.CenterX;
        var dz = z - site.CenterZ;
        return dx * dx + dz * dz < (radius + Reach) * (radius + Reach);
    }

    /// <summary>The site's rock outcrops: hashed spots on the hill's flanks, clear of the mouth.</summary>
    internal static GardenOutcrop[] OutcropsOf(ulong hash)
    {
        var outcrops = new GardenOutcrop[GardenConfig.Outcrops];
        for (var i = 0; i < outcrops.Length; i++)
        {
            // Round the hill from one side of the mouth (at -u) to the other
            var turn = (i + 0.15f + 0.7f * SplitMix64.Unit(hash, 40 + 3 * i)) / outcrops.Length;
            var angle = MathF.PI + MathF.Tau * (0.1f + 0.8f * turn);
            var distance = GardenConfig.HillRadius * MathUtils.Lerp(0.42f, 0.9f, SplitMix64.Unit(hash, 41 + 3 * i));
            outcrops[i] = new GardenOutcrop(MathF.Cos(angle) * distance, MathF.Sin(angle) * distance,
                MathUtils.Lerp(GardenConfig.OutcropMinRadius, GardenConfig.OutcropMaxRadius, SplitMix64.Unit(hash, 42 + 3 * i)));
        }
        return outcrops;
    }

    /// <summary>The site's knolls, whose sum makes the hill's uneven back: a broad summit off the middle, a lower one beside
    /// it, and a spur running out over one side, away from the mouth.</summary>
    internal static GardenKnoll[] KnollsOf(ulong hash)
    {
        var summit = MathF.Tau * SplitMix64.Unit(hash, 70);
        return
        [
            Knoll(71, summit, 5f, 14f, 28f, 36f, 10f, 15f),
            Knoll(75, summit + MathF.PI * (0.6f + 0.8f * SplitMix64.Unit(hash, 74)), 14f, 24f, 20f, 28f, 4f, 8f),
            // The mouth lies at the angle pi
            Knoll(80, MathF.PI * (1.2f * SplitMix64.Unit(hash, 79) - 0.6f), 34f, 42f, 18f, 26f, 5f, 9f),
        ];

        GardenKnoll Knoll(int roll, float angle, float near, float far, float narrow, float wide, float low, float high)
        {
            var distance = MathUtils.Lerp(near, far, SplitMix64.Unit(hash, roll));
            return new GardenKnoll(MathF.Cos(angle) * distance, MathF.Sin(angle) * distance,
                MathUtils.Lerp(narrow, wide, SplitMix64.Unit(hash, roll + 1)),
                MathUtils.Lerp(low, high, SplitMix64.Unit(hash, roll + 2)));
        }
    }

    /// <summary>Puts the garden's land over the natural column at (<paramref name="x"/>, <paramref name="z"/>):
    /// <paramref name="held"/> says whether the landmass had one, <paramref name="plateBaseY"/> its plate's base. Returns
    /// whether the column holds land now, <paramref name="bottom"/>..<paramref name="top"/>.</summary>
    internal static bool ShapeColumn(GardenSite site, int x, int z, bool held, int plateBaseY, ref int bottom, ref int top)
    {
        var dx = x - site.CenterX;
        var dz = z - site.CenterZ;
        if (Math.Abs(dx) > Reach || Math.Abs(dz) > Reach) return held;
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        var rim = RimAt(x, z);
        if (distance >= rim + GardenConfig.RiftBlocks) return held;

        var merges = held && Math.Abs(plateBaseY - site.BaseY) <= GardenConfig.MergeBaseRows;
        if (distance >= rim) return merges;

        var rows = TopRows(site, x, z, distance);
        var ownTop = site.BaseY + rows;
        var ownBottom = site.BaseY - 1 - KeelRows(x, z, distance, rim);
        if (merges)
        {
            var natural = MathUtils.SmoothStep(rim - GardenConfig.BlendBlocks, rim, distance);
            // The slopes run out over the plate's own relief, so the two are one land
            var relief = MathUtils.SmoothStep(ReliefFrom(site, x, z), rim, distance);
            ownTop = Math.Min((int)MathF.Round(MathUtils.Lerp(site.BaseY, top, relief)) + rows, Math.Max(top, site.TopY));
            ownBottom = Math.Min(ownTop - 1, (int)MathF.Round(MathUtils.Lerp(ownBottom, bottom, natural)));
        }
        bottom = ownBottom;
        top = ownTop;
        return true;
    }

    /// <summary>The highest row of the garden's land at world column (<paramref name="x"/>, <paramref name="z"/>) well
    /// inside its rim, where it is the garden's own.</summary>
    internal static int TopAt(GardenSite site, int x, int z)
    {
        float dx = x - site.CenterX, dz = z - site.CenterZ;
        return site.BaseY + TopRows(site, x, z, MathF.Sqrt(dx * dx + dz * dz));
    }

    private static float RimAt(int x, int z) =>
        GardenConfig.RimMinBlocks + GardenConfig.RimWobbleBlocks * Share(SkyIslands.OutlineNoise.GetNoise(x, z));

    // How far out the plate's own relief starts: later before the mouth, whose path lies level
    private static float ReliefFrom(GardenSite site, int x, int z)
    {
        var (u, v) = site.ToLocal(x, z);
        const float level = GardenConfig.RimMinBlocks - GardenConfig.BlendBlocks;
        return u >= 0 ? GardenConfig.ReliefFromBlocks
            : MathUtils.Lerp(level, GardenConfig.ReliefFromBlocks, MathUtils.SmoothStep(DellHalf, DellWide, Math.Abs(v)));
    }

    // The rows of the hill, or of the gently uneven ground round it, over the site's ground row
    private static int TopRows(GardenSite site, int x, int z, float distance)
    {
        var (u, v) = site.ToLocal(x, z);
        var folds = Share(SkyIslands.TopNoise.GetNoise(x + FoldOffset, z));
        var rows = SlopeRows(site, x, z, u, v, distance);
        rows += GardenConfig.FoldRows * folds * MathUtils.SmoothStep(0f, 10f, rows);
        // The mouth lies in a dell: the slopes draw back to either side of it and close over it farther in
        var before = 1f - MathUtils.SmoothStep(GardenMouth.FaceU + 1, GardenMouth.FaceU + 14, u);
        rows *= 1f - before * (1f - MathUtils.SmoothStep(DellHalf, DellWide, Math.Abs(v)));
        rows = Math.Max(rows, LeastHillRows(distance));
        if (rows < 1.9f && !GardenMouth.OnApproach(u, v))
            rows = Math.Max(rows, 1.9f * folds * MathUtils.SmoothStep(GardenConfig.HillRadius, GardenConfig.HillRadius + 6f, distance));

        foreach (var outcrop in site.Outcrops)
        {
            var share = OutcropShare(outcrop, u, v);
            if (share > 0f) rows += GardenConfig.OutcropRows * MathF.Sqrt(share);
        }
        return Math.Min(GardenConfig.HillMaxRows, Math.Max((int)(rows + 0.5f), GardenMouth.RockRows(u, v)));
    }

    // The hill's broad back with the knolls on it, and its slopes down to a foot that wanders in and out, inside the rim
    private static float SlopeRows(GardenSite site, int x, int z, int u, int v, float distance)
    {
        var wander = Share(1.4f * SkyIslands.OutlineNoise.GetNoise(0.6f * x, 0.6f * z + FootOffset));
        var foot = Math.Min(RimAt(x, z) - 1f, MathUtils.Lerp(GardenConfig.FootMinBlocks, GardenConfig.FootMaxBlocks, wander));
        var slope = 1f - MathUtils.SmoothStep(GardenConfig.SlopeFromBlocks, foot, distance);
        var rows = GardenConfig.HillCoverRows;
        foreach (var knoll in site.Knolls)
        {
            var du = u - knoll.U;
            var dv = v - knoll.V;
            var share = 1f - (du * du + dv * dv) / (knoll.Radius * knoll.Radius);
            if (share > 0f) rows += knoll.Rows * share * share;
        }
        return rows * slope;
    }

    /// <summary>Whether the local column lies on one of the site's outcrops: bare rock on top.</summary>
    internal static bool OnOutcrop(GardenSite site, int u, int v)
    {
        foreach (var outcrop in site.Outcrops)
            if (OutcropShare(outcrop, u, v) > 0f) return true;
        return false;
    }

    // 1 in the middle of an outcrop, 0 at its edge and past it
    private static float OutcropShare(in GardenOutcrop outcrop, int u, int v)
    {
        var du = u - outcrop.U;
        var dv = v - outcrop.V;
        return 1f - (du * du + dv * dv) / (outcrop.Radius * outcrop.Radius);
    }

    // The keel under the ground row: flat and deep under the dungeon, a bowl's side out to the rim, stalactites under it
    private static int KeelRows(int x, int z, float distance, float rim)
    {
        var fall = MathUtils.Clamp01((distance - GardenConfig.KeelFlatBlocks) / (rim - GardenConfig.KeelFlatBlocks));
        var bowl = MathF.Sqrt(1f - fall * fall);
        var depth = GardenConfig.KeelDepth + GardenConfig.KeelNoiseRows * Share(SkyIslands.TopNoise.GetNoise(x, z + KeelOffset));
        var drip = (SkyIslands.StalactiteNoise.GetNoise(x, z) - SkyIslandConfig.IslandStalactiteThreshold)
                   / (1f - SkyIslandConfig.IslandStalactiteThreshold);
        return (int)(Math.Max(GardenConfig.KeelMinDepth, depth * bowl)
                     + Math.Max(0f, drip) * SkyIslandConfig.IslandStalactiteMax * bowl);
    }

    // A noise value as a 0..1 share
    private static float Share(float noise) => MathUtils.Clamp01(0.5f + 0.5f * noise);
}
