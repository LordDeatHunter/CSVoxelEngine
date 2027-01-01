using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// The belly of the larger islands: the hulls round the middle of the body hang deeper, and a broad rounded lobe fused under
/// them, a little off the middle, carries the lowest rock. The larger the island, the deeper it hangs for its size. The
/// forms that live by their outline or their air (a plate, a hole, an arch, a neck, a point) keep theirs, and a crescent
/// only fills out round its bay. Pure.
/// </summary>
internal static class SkyIslandKeel
{
    /// <summary>Deepens the laid <paramref name="lobes"/> of an island of <paramref name="size"/> and hangs its keel.</summary>
    internal static void Hang(List<SkyLobe> lobes, SplitMix64 rolls, SkyIslandForm form, float size)
    {
        if (size < SkyIslandBodyConfig.KeelFromReach
            || form is not (SkyIslandForm.Hull or SkyIslandForm.Cluster or SkyIslandForm.Ledge or SkyIslandForm.Crescent)) return;
        var grown = MathUtils.SmoothStep(SkyIslandBodyConfig.KeelFromReach, SkyIslandBodyConfig.KeelFullReach, size);
        var depth = MathF.Min(SkyIslandBodyConfig.KeelMaxDepth,
            size * MathUtils.Lerp(SkyIslandBodyConfig.KeelMinShare, SkyIslandBodyConfig.KeelMaxShare, grown)
                 * rolls.NextFloat(1f - SkyIslandBodyConfig.KeelVary, 1f + SkyIslandBodyConfig.KeelVary));
        var (x, z, body) = MiddleOf(lobes, form, size);
        Deepen(lobes, form, x, z, body, depth);
        if (form == SkyIslandForm.Crescent) return;

        // Its top lies well inside the rock over it, so the land above never shows it
        var radius = body * rolls.NextFloat(SkyIslandBodyConfig.KeelMinWidth, SkyIslandBodyConfig.KeelMaxWidth);
        var angle = rolls.NextFloat() * MathF.Tau;
        var off = body * rolls.NextFloat(SkyIslandBodyConfig.KeelMinOff, SkyIslandBodyConfig.KeelMaxOff);
        lobes.Add(new SkyLobe(x + MathF.Cos(angle) * off, -0.3f * depth, z + MathF.Sin(angle) * off, radius,
            radius * rolls.NextFloat(0.74f, 1f), rolls.NextFloat() * MathF.PI, MathF.Max(2f, 0.17f * depth), 0.7f * depth, rolls.NextFloat(2f, 2.5f)));
    }

    // The column the land weighs on, and the reach of the body round it
    private static (float X, float Z, float Body) MiddleOf(List<SkyLobe> lobes, SkyIslandForm form, float size)
    {
        if (form is SkyIslandForm.Hull or SkyIslandForm.Ledge) return (lobes[0].X, lobes[0].Z, 0.5f * (lobes[0].RadiusX + lobes[0].RadiusZ));
        float x = 0f, z = 0f, sum = 0f;
        foreach (var lobe in lobes)
        {
            var weight = lobe.RadiusX * lobe.RadiusZ;
            (x, z, sum) = (x + lobe.X * weight, z + lobe.Z * weight, sum + weight);
        }

        return (x / sum, z / sum, 0.58f * size);
    }

    // The hulls near the middle hang halfway down to the keel, those at the rim hardly deeper than they did
    private static void Deepen(List<SkyLobe> lobes, SkyIslandForm form, float x, float z, float body, float depth)
    {
        // A ledge's stem and shelves stay as they are
        var count = form == SkyIslandForm.Ledge ? 1 : lobes.Count;
        for (var i = 0; i < count; i++)
        {
            var lobe = lobes[i];
            var away = MathF.Sqrt((lobe.X - x) * (lobe.X - x) + (lobe.Z - z) * (lobe.Z - z)) / body;
            var wanted = depth * MathUtils.Lerp(0.62f, 0.2f, MathUtils.Clamp01(away)) * MathF.Min(1f, 1.3f * lobe.Radius / body);
            if (wanted + lobe.Y > lobe.Bottom) lobes[i] = lobe with { Bottom = wanted + lobe.Y };
        }
    }
}
