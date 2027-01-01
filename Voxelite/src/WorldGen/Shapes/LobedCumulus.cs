using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// Grows a chunky cumulus: a main lobe and a few smaller overlapping ones, each a flattened ellipsoid that curves in
/// below as it does above, at slightly different heights. Every lobe's middle section lies inside the main lobe and no
/// lobe reaches past the radius, so the cloud is one body inside its bounds.
/// </summary>
internal static class LobedCumulus
{
    // Under this a lobe has too few rows to look round
    private const float MinHalf = 3.2f;

    /// <summary>
    /// Grows a cloud of <paramref name="form"/> round (<paramref name="centerX"/>, <paramref name="centerZ"/>), its main
    /// lobe widest at <paramref name="waistY"/>: the main lobe <paramref name="mainShare"/> of <paramref name="radius"/>
    /// wide, 3 to 6 more lobes rolled from <paramref name="hash"/>, each lobe <paramref name="flatness"/> as tall as it is
    /// wide, all cut at <paramref name="capY"/>.
    /// </summary>
    internal static PuffCloud Grow(CloudForm form, float centerX, float waistY, float centerZ, float radius, float mainShare,
        float flatness, int capY, ulong hash)
    {
        var puffs = new CloudPuff[4 + (int)(SplitMix64.Unit(hash, 7) * 4f)];
        var main = MathF.Max(3.5f, radius * mainShare);
        puffs[0] = new CloudPuff(centerX, waistY, centerZ, main, MathF.Max(MinHalf, main * flatness));
        for (var k = 1; k < puffs.Length; k++)
        {
            var size = SplitMix64.Unit(hash, 8 + 3 * k);
            var lobe = MathF.Max(3f, radius * (0.3f + 0.2f * size));
            // Inside the main lobe by two cells, so the two bodies always share a face, and never past the radius
            var reach = MathF.Max(0f, MathF.Min(radius - lobe, main - 2f));
            var distance = reach * (0.45f + 0.55f * SplitMix64.Unit(hash, 9 + 3 * k));
            var angle = SplitMix64.Unit(hash, 10 + 3 * k) * MathF.Tau;
            var half = MathF.Max(MinHalf, lobe * flatness * (0.8f + 0.5f * size));
            // Never so far up or down that the lobe leaves the main lobe's waist
            var y = waistY + half * (SplitMix64.Unit(hash, 40 + k) - 0.5f);
            puffs[k] = new CloudPuff(centerX + MathF.Cos(angle) * distance, y, centerZ + MathF.Sin(angle) * distance, lobe, half);
        }

        return new PuffCloud(form, puffs, capY);
    }
}
