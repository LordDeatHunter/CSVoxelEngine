using System;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>Pure cone, caldera and integer deep-volume geometry (the shaft itself is <see cref="VolcanoShaft"/>).</summary>
internal static class VolcanoShape
{
    private const int CenterY = WorldGenerationConfig.VolcanoChamberCenterY;
    private const int Radius = WorldGenerationConfig.VolcanoChamberRadius;
    private const int HalfHeight = WorldGenerationConfig.VolcanoChamberHalfHeight;
    private const int Shell = WorldGenerationConfig.VolcanoChamberLining;
    private const int VeinSalt = 0x7D3;
    private static readonly int[] ShellRadii = BuildShellRadii();
    private static readonly int[] InteriorRadii = BuildInteriorRadii();

    internal static int ChamberBottom => CenterY - (HalfHeight - 1) - Shell;
    internal static int ChamberTop => CenterY + (HalfHeight - 1) + Shell;
    internal static int ChamberReach => ShellRadii[HalfHeight + Shell];

    /// <summary>The farthest any deep cell (the chamber's shell or a room's) lies from the axis, per horizontal axis.</summary>
    internal static int DeepReach => Math.Max(ChamberReach, VolcanoShaft.Reach);

    /// <summary>The lowest cell the dungeon's rooms own: under the antechamber's floor.</summary>
    internal static int ShaftBottom => VolcanoLayout.GateLevel - 2 - WorldGenerationConfig.VolcanoShaftLining;

    // The strict ellipsoid inequality is represented exactly by an integer squared-radius
    // limit. A precomputed per-height shell radius keeps integer square roots out of fill loops.
    private static long InteriorLimit(int dy)
    {
        var vertical = (long)HalfHeight * HalfHeight - (long)dy * dy;
        return vertical <= 0 ? -1 : ((long)Radius * Radius * vertical - 1)
            / ((long)HalfHeight * HalfHeight);
    }

    /// <summary>The chamber's open horizontal radius at height <paramref name="y"/>, axis-relative; 0 above or below it.</summary>
    internal static double InteriorRadius(int y) => Math.Sqrt(Math.Max(0, InteriorLimit(y - CenterY)));

    private static int[] BuildShellRadii()
    {
        var radii = new int[2 * (HalfHeight + Shell) + 1];
        for (var dy = -HalfHeight - Shell; dy <= HalfHeight + Shell; dy++)
        {
            var limit = -1L;
            for (var k = -Shell; k <= Shell; k++)
                limit = Math.Max(limit, InteriorLimit(dy + k));
            if (limit < 0) continue;
            radii[dy + HalfHeight + Shell] = WholeRoot(limit) + Shell;
        }
        return radii;
    }

    // The chamber's outline at each height: a PixelCircle of this radius (-1 where the chamber is closed)
    private static int[] BuildInteriorRadii()
    {
        var radii = new int[2 * HalfHeight + 1];
        for (var dy = -HalfHeight; dy <= HalfHeight; dy++)
        {
            var limit = InteriorLimit(dy);
            radii[dy + HalfHeight] = limit < 0 ? -1 : WholeRoot(limit);
        }
        return radii;
    }

    private static int WholeRoot(long limit)
    {
        var radius = (long)Math.Sqrt(limit);
        while ((radius + 1) * (radius + 1) <= limit) radius++;
        while (radius * radius > limit) radius--;
        return checked((int)radius);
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
        var shaft = maxY >= ShaftBottom && minY <= VolcanoShaft.Top(site)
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

    /// <summary>The crater floor's height at a column inside the crater: a funnel falling
    /// <see cref="WorldGenerationConfig.VolcanoFunnelDepth"/> blocks from <see cref="VolcanoSite.Floor"/> at the crater's
    /// edge to the shaft's throat (<see cref="VolcanoShaft.ThroatTop"/>), flat within
    /// <see cref="VolcanoShaft.ThroatRadius"/> of the center.</summary>
    internal static int CraterFloorAt(VolcanoSite site, float x, float z)
    {
        var r = Distance(site, x, z);
        const float throat = VolcanoShaft.ThroatRadius;
        if (r <= throat) return VolcanoShaft.ThroatTop(site);
        var t = Math.Clamp((r - throat) / Math.Max(1f, site.CraterRadius - throat), 0f, 1f);
        return site.Floor - (int)MathF.Round(WorldGenerationConfig.VolcanoFunnelDepth * (1f - t));
    }

    /// <summary>Exact identity outside the nominal disc. The crater floor is an assignment;
    /// the wall rises into a soft-ceiled shoulder and the cone reaches zero at its edge.</summary>
    internal static float HeightAt(VolcanoSite site, float x, float z, float input)
    {
        if (!site.Exists) return input;
        var r = Distance(site, x, z);
        if (r >= site.Radius) return input;
        if (r < site.CraterRadius) return CraterFloorAt(site, x, z);

        var t = r / site.Radius;
        var body = MathF.Pow(1f - t * t, 1.5f);
        var shoulder = MathF.Max(input, TerrainPeaks.DynamicSoftCeiling(input + site.Rise * body));
        var wallT = (r - site.CraterRadius) / WorldGenerationConfig.VolcanoWallWidth;
        if (wallT >= 1f) return shoulder;
        return MathUtils.Lerp(site.Floor, shoulder, MathUtils.SmoothStep(wallT));
    }

    /// <summary>Classify the crater funnel, the dungeon (<see cref="VolcanoShaft"/>, its shaft and rooms) and the
    /// chamber it leads into. Deep ownership is explicit site data; no profile or column lookup enters this geometry.</summary>
    internal static VolcanoCell Classify(VolcanoSite site, int x, int y, int z, int finalHeight)
    {
        if (!site.Exists) return VolcanoCell.None;
        if (!site.Deep.Exists) return ClassifyCaldera(site, x, y, z, finalHeight);
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        // Reject distant coordinates before squaring: even int endpoints can exceed long
        // when their difference is squared, while no deep cell reaches past this bound.
        var reach = DeepReach;
        if (dx < -reach || dx > reach || dz < -reach || dz > reach)
            return ClassifyCaldera(site, x, y, z, finalHeight);
        var dy = (long)y - CenterY;
        if (dy > -HalfHeight && dy < HalfHeight && PixelCircle.Contains(InteriorRadii[dy + HalfHeight], dx, dz))
            return VolcanoArena.ChamberCell(site, dx, y, dz);
        if (y >= ShaftBottom)
        {
            var shaft = VolcanoShaft.Cell(site, dx, y, dz);
            if (shaft != VolcanoCell.None) return shaft;
        }
        var caldera = ClassifyCaldera(site, x, y, z, finalHeight);
        if (caldera != VolcanoCell.None) return caldera;
        var shellRadius = ShellRadiusAt(y);
        if (shellRadius <= 0 || !PixelCircle.Contains(shellRadius, dx, dz)) return VolcanoCell.None;
        // Clumps of glowing magma in the chamber's shell hint at its far wall and roof
        return SplitMix64.Unit(SplitMix64.Hash((x >> 1) + VeinSalt, y >> 1, z >> 1), 0) < WorldGenerationConfig.VolcanoChamberVeinShare
            ? VolcanoCell.Magma : VolcanoCell.Lining;
    }

    private static VolcanoCell ClassifyCaldera(VolcanoSite site, int x, int y, int z, int finalHeight)
    {
        if (!InCrater(site, x, z) || finalHeight != CraterFloorAt(site, x, z)) return VolcanoCell.None;
        return y < finalHeight - WorldGenerationConfig.VolcanoLiningThickness || y > finalHeight
            ? VolcanoCell.None : VolcanoCell.Lining;
    }
}
