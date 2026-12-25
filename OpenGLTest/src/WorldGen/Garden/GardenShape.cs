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
/// The noises only ever add to the hill and to the keel, so <see cref="LeastHillRows"/> and
/// <see cref="GardenConfig.KeelDepth"/> are what is there whatever the seed: the dungeon is laid under those.
/// </para>
/// </summary>
internal static class GardenShape
{
    /// <summary>The farthest column from the middle the garden shapes.</summary>
    internal const int Reach = (int)(GardenConfig.RimMinBlocks + GardenConfig.RimWobbleBlocks + GardenConfig.RiftBlocks) + 1;

    /// <summary>The radius of the volume the garden's lock covers: every shell cell lies inside it.</summary>
    internal const int VolumeRadius = 54;

    /// <summary>The most rows the garden fills over and under its ground.</summary>
    internal const int MaxUp = GardenConfig.HillMaxRows + GardenConfig.TreeRows;
    internal const int MaxDown = (int)(GardenConfig.KeelDepth + GardenConfig.KeelNoiseRows) + SkyIslandConfig.IslandStalactiteMax
                                 + SkyIslandConfig.SkyVineMaxLength + 2;

    // Offsets into the shared noises, so the hill does not repeat the land round it
    private const float ShoulderOffset = 3041f;
    private const float KeelOffset = 6143f;

    /// <summary>The hill's rows over the ground <paramref name="distance"/> from its middle before anything is added: the
    /// least it can be there. Falls with the distance.</summary>
    internal static float LeastHillRows(float distance) =>
        distance >= GardenConfig.HillRadius ? 0f
            : MathF.Floor(GardenConfig.HillHeight * (1f - MathF.Pow(distance / GardenConfig.HillRadius, GardenConfig.HillExponent)));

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

        var ownTop = site.BaseY + TopRows(site, x, z, distance);
        var ownBottom = site.BaseY - 1 - KeelRows(x, z, distance, rim);
        if (merges)
        {
            var natural = MathUtils.SmoothStep(rim - GardenConfig.BlendBlocks, rim, distance);
            ownTop = (int)MathF.Round(MathUtils.Lerp(ownTop, top, natural));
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

    // The rows of the hill, or of the gently uneven ground round it, over the site's ground row
    private static int TopRows(GardenSite site, int x, int z, float distance)
    {
        var (u, v) = site.ToLocal(x, z);
        var shoulders = Share(SkyIslands.TopNoise.GetNoise(x + ShoulderOffset, z));
        var wander = Share(SkyIslands.OutlineNoise.GetNoise(x, z + ShoulderOffset));
        // The foot does not wander out over the mouth
        if (u < 0) wander *= MathUtils.SmoothStep(5f, 16f, Math.Abs(v));
        var reached = distance * (1f - GardenConfig.HillWobble * wander);
        var rows = 0f;
        if (reached < GardenConfig.HillRadius)
        {
            rows = GardenConfig.HillHeight * (1f - MathF.Pow(reached / GardenConfig.HillRadius, GardenConfig.HillExponent));
            // The shoulders swell on the flanks only: the top stays level for the tree, the foot meets the ground
            var flank = MathUtils.SmoothStep(8f, 22f, distance) * MathUtils.SmoothStep(0f, 10f, rows);
            rows += GardenConfig.ShoulderRows * shoulders * flank;
        }
        else if (!GardenMouth.OnApproach(u, v))
        {
            rows = 1.9f * shoulders * MathUtils.SmoothStep(GardenConfig.HillRadius, GardenConfig.HillRadius + 6f, reached);
        }

        foreach (var outcrop in site.Outcrops)
        {
            var share = OutcropShare(outcrop, u, v);
            if (share > 0f) rows += GardenConfig.OutcropRows * MathF.Sqrt(share);
        }
        return Math.Min(GardenConfig.HillMaxRows, Math.Max((int)(rows + 0.5f), GardenMouth.RockRows(u, v)));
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
