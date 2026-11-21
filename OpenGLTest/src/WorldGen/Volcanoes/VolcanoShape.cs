using System;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>Pure cone, caldera and integer deep-volume geometry (the shaft itself is <see cref="VolcanoShaft"/>).</summary>
internal static class VolcanoShape
{
    private const int CenterY = WorldGenerationConfig.VolcanoChamberCenterY;
    private const int Radius = WorldGenerationConfig.VolcanoChamberRadius;
    private const int HalfHeight = WorldGenerationConfig.VolcanoChamberHalfHeight;
    private const int Shell = WorldGenerationConfig.VolcanoChamberLining;
    private static readonly int[] ShellRadii = BuildShellRadii();

    internal static int ChamberBottom => CenterY - (HalfHeight - 1) - Shell;
    internal static int ChamberTop => CenterY + (HalfHeight - 1) + Shell;
    internal static int ChamberReach => ShellRadii[HalfHeight + Shell];

    // The strict ellipsoid inequality is represented exactly by an integer squared-radius
    // limit. A precomputed per-height shell radius keeps integer square roots out of fill loops.
    private static long InteriorLimit(int dy)
    {
        var vertical = (long)HalfHeight * HalfHeight - (long)dy * dy;
        return vertical <= 0 ? -1 : ((long)Radius * Radius * vertical - 1)
            / ((long)HalfHeight * HalfHeight);
    }

    private static int[] BuildShellRadii()
    {
        var radii = new int[2 * (HalfHeight + Shell) + 1];
        for (var dy = -HalfHeight - Shell; dy <= HalfHeight + Shell; dy++)
        {
            var limit = -1L;
            for (var k = -Shell; k <= Shell; k++)
                limit = Math.Max(limit, InteriorLimit(dy + k));
            if (limit < 0) continue;
            var radius = (long)Math.Sqrt(limit);
            while ((radius + 1) * (radius + 1) <= limit) radius++;
            while (radius * radius > limit) radius--;
            radii[dy + HalfHeight + Shell] = checked((int)radius) + Shell;
        }
        return radii;
    }

    private static int ShellRadiusAt(int y)
    {
        var dy = (long)y - CenterY;
        return dy < -HalfHeight - Shell || dy > HalfHeight + Shell
            ? 0 : ShellRadii[(int)dy + HalfHeight + Shell];
    }

    internal static bool InDeepBox(VolcanoSite site, int minX, int minY, int minZ,
        int maxX, int maxY, int maxZ)
    {
        if (!site.Deep.Exists) return false;
        var ax = (long)site.Deep.AxisX;
        var az = (long)site.Deep.AxisZ;
        var chamber = maxY >= ChamberBottom && minY <= ChamberTop
            && minX <= ax + ChamberReach && maxX >= ax - ChamberReach
            && minZ <= az + ChamberReach && maxZ >= az - ChamberReach;
        var shaft = maxY > CenterY && minY <= site.Floor
            && minX <= ax + VolcanoShaft.Reach && maxX >= ax - VolcanoShaft.Reach
            && minZ <= az + VolcanoShaft.Reach && maxZ >= az - VolcanoShaft.Reach;
        return chamber || shaft;
    }

    internal static float Distance(VolcanoSite site, float x, float z) =>
        MathF.Sqrt((x - site.X) * (x - site.X) + (z - site.Z) * (z - site.Z));

    internal static bool InCrater(VolcanoSite site, float x, float z) =>
        site.Exists && Distance(site, x, z) < site.CraterRadius;

    internal static bool InGuard(VolcanoSite site, float x, float z) =>
        site.Exists && Distance(site, x, z) < site.CraterRadius + WorldGenerationConfig.VolcanoGuard;

    /// <summary>Whether a column lies on the crater floor's outer ring of glowing magma, where it meets the wall.</summary>
    internal static bool OnMagmaRim(VolcanoSite site, float x, float z) =>
        InCrater(site, x, z)
        && Distance(site, x, z) >= site.CraterRadius - WorldGenerationConfig.VolcanoLiningThickness;

    /// <summary>Exact identity outside the nominal disc. The crater floor is an assignment;
    /// the wall rises into a soft-ceiled shoulder and the cone reaches zero at its edge.</summary>
    internal static float HeightAt(VolcanoSite site, float x, float z, float input)
    {
        if (!site.Exists) return input;
        var r = Distance(site, x, z);
        if (r >= site.Radius) return input;
        if (r < site.CraterRadius) return site.Floor;

        var t = r / site.Radius;
        var body = MathF.Pow(1f - t * t, 1.5f);
        var shoulder = MathF.Max(input, TerrainPeaks.DynamicSoftCeiling(input + site.Rise * body));
        var wallT = (r - site.CraterRadius) / WorldGenerationConfig.VolcanoWallWidth;
        if (wallT >= 1f) return shoulder;
        return MathUtils.Lerp(site.Floor, shoulder, MathUtils.SmoothStep(wallT));
    }

    /// <summary>Classify the crater floor, the open dungeon shaft (<see cref="VolcanoShaft"/>) and the chamber it
    /// descends into. Deep ownership is explicit site data; no profile or column lookup enters this geometry.</summary>
    internal static VolcanoCell Classify(VolcanoSite site, int x, int y, int z, int finalHeight)
    {
        if (!site.Exists) return VolcanoCell.None;
        if (!site.Deep.Exists) return ClassifyCaldera(site, x, y, z, finalHeight);
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        // Reject distant coordinates before squaring: even int endpoints can exceed long
        // when their difference is squared, while no deep cell reaches past this bound.
        if (dx < -ChamberReach || dx > ChamberReach || dz < -ChamberReach || dz > ChamberReach)
            return ClassifyCaldera(site, x, y, z, finalHeight);
        var squared = dx * dx + dz * dz;
        var dy = (long)y - CenterY;
        if (dy > -HalfHeight && dy < HalfHeight && squared <= InteriorLimit((int)dy))
            return VolcanoShaft.ChamberCell(site, dx, y, dz, squared);
        if (y > CenterY && y <= site.Floor)
        {
            var shaft = VolcanoShaft.TubeCell(site, dx, y, dz, squared);
            if (shaft != VolcanoCell.None) return shaft;
        }
        var caldera = ClassifyCaldera(site, x, y, z, finalHeight);
        if (caldera != VolcanoCell.None) return caldera;
        var shellRadius = ShellRadiusAt(y);
        return shellRadius > 0 && squared <= (long)shellRadius * shellRadius ? VolcanoCell.Lining : VolcanoCell.None;
    }

    private static VolcanoCell ClassifyCaldera(VolcanoSite site, int x, int y, int z, int finalHeight)
    {
        if (!InCrater(site, x, z) || finalHeight != site.Floor) return VolcanoCell.None;
        if (y < finalHeight - WorldGenerationConfig.VolcanoLiningThickness || y > finalHeight) return VolcanoCell.None;
        return y == finalHeight && OnMagmaRim(site, x, z) ? VolcanoCell.Magma : VolcanoCell.Lining;
    }
}
