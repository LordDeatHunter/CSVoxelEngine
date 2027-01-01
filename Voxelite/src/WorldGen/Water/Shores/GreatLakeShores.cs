using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Water.Shores;

/// <summary>
/// The shore forms of a <see cref="GreatLakes"/> lake, sized to its lobes. They only add land inside its outline, whose
/// ground was measured with the lake: every column there floods to the lake's one surface or stands over it, so no form can
/// open its banks. The bays are what the forms leave between them.
/// </summary>
internal static class GreatLakeShores
{
    /// <summary>The forms round the lobes of <paramref name="site"/>, rolled from its cell's hash.</summary>
    internal static ShoreForms Lay(in GreatLakeSite site, ulong hash)
    {
        if (!GrandLakeConfig.ShoreFormsEnabled || WorldSeed.Profile != WorldGenProfile.Dynamic) return ShoreForms.None;
        var forms = new List<ShoreForm>();
        for (var k = 0; k < site.LobeCount; k++)
        {
            var lobe = site.Lobe(k);
            var slot = SplitMix64.Mix(hash + 31UL * (ulong)(k + 1));
            var before = ShoreFormKind.Calm;
            var angle = SplitMix64.Unit(slot, 22) * GrandLakeConfig.GreatLakeSlotShare;
            while (angle < MathF.Tau - 0.5f * GrandLakeConfig.GreatLakeSlotShare)
            {
                var kind = LandKind(ShoreFormLayout.KindOf(slot, before));
                var (sin, cos) = MathF.SinCos(angle);
                // The outline's middle, the shape noise pulling it in by up to its amplitude
                var out0 = lobe.Radius * (1f - 0.5f * WorldGenerationConfig.GreatLakeShapeAmplitude);
                var (x, z) = (lobe.X + cos * out0, lobe.Z + sin * out0);
                if (!InOtherLobe(site, k, x, z))
                    ShoreFormLayout.Add(forms, kind, slot, new ShoreFormLayout.Anchor(x, z, -cos, -sin,
                        lobe.Radius * MathUtils.Lerp(GrandLakeConfig.GreatLakeReachMin, GrandLakeConfig.GreatLakeReachMax,
                            SplitMix64.Unit(slot, 21))), GrandLakeConfig.GreatLakeHeadlandShare);
                before = kind;
                angle += GrandLakeConfig.GreatLakeSlotShare * MathUtils.Lerp(0.75f, 1.35f, SplitMix64.Unit(slot, 20));
                slot = SplitMix64.Mix(slot);
            }
        }
        return new ShoreForms([.. forms]);
    }

    /// <summary>Whether (x, z) stands on a land form of a great lake, and where on it.</summary>
    internal static bool TryForm(float x, float z, out ShoreSample shore)
    {
        shore = ShoreSample.None;
        if (!GrandLakeConfig.ShoreFormsEnabled || WorldSeed.Profile != WorldGenProfile.Dynamic
            || GreatLakes.Sample(x, z, out _, out _, out _, out _, out _, out _, out var cell) <= 0f
            || GreatLakes.SiteAt(cell.X, cell.Z).Shores is not { } shores)
            return false;
        shore = shores.Sample(x, z);
        return shore.Land < 0f;
    }

    /// <summary>The floor the lake reports at (x, z) with its forms standing in it: over the
    /// <paramref name="surface"/> on one (<see cref="LakeIslands.CarveTarget"/> lifts the column to it), and
    /// <paramref name="floor"/> held up by the shallows beside one.</summary>
    internal static int FloorAt(ShoreForms shores, float x, float z, int surface, int floor)
    {
        var s = shores.Sample(x, z);
        if (s.Land < 0f) return surface + 1 + (int)MathF.Round(s.Rise);
        return s.Apron < surface - floor ? Math.Max(floor, surface - 1 - (int)MathF.Round(s.Apron)) : floor;
    }

    // Water cannot be dug past the measured rim: a tongue takes a bay's or an inlet's place
    private static ShoreFormKind LandKind(ShoreFormKind kind) => kind switch
    {
        ShoreFormKind.Bay => ShoreFormKind.Hook,
        ShoreFormKind.Inlet => ShoreFormKind.Tongue,
        _ => kind,
    };

    private static bool InOtherLobe(in GreatLakeSite site, int own, float x, float z)
    {
        for (var k = 0; k < site.LobeCount; k++)
        {
            if (k == own) continue;
            var lobe = site.Lobe(k);
            if ((x - lobe.X) * (x - lobe.X) + (z - lobe.Z) * (z - lobe.Z) < lobe.Radius * lobe.Radius) return true;
        }
        return false;
    }
}
