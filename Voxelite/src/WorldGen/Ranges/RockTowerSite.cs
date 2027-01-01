using System;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>Which kind of tower a <see cref="RockTowerSite"/> is.</summary>
internal enum RockTowerKind : byte
{
    /// <summary>Squarish gray tiers with a jagged crown and a scree apron.</summary>
    Dolomite,
    /// <summary>A round limestone tower with a domed, green top and green ledges.</summary>
    Karst,
}

/// <summary>
/// One footprint of a <see cref="RockTowerSite"/>: a turned, stretched superellipse of <see cref="Radius"/> holding a
/// stack of tiers, each a nested footprint (<see cref="TierShare"/> of the radius, descending) that adds its
/// <see cref="TierHeight"/> across a thin wall. Several lobes of one site overlap into a massif.
/// </summary>
internal sealed record TowerLobe(float CenterX, float CenterZ, float Radius, float Cos, float Sin, float Aspect,
    float Squareness, float[] TierShare, float[] TierHeight)
{
    /// <summary>The distance of (x, z) from the lobe's center in radii: 1 on the base tier's outline.</summary>
    internal float Distance(float x, float z)
    {
        var dx = x - CenterX;
        var dz = z - CenterZ;
        var u = MathF.Abs(dx * Cos + dz * Sin);
        var v = MathF.Abs((dz * Cos - dx * Sin) / Aspect);
        var round = MathF.Sqrt(u * u + v * v);
        u *= u;
        v *= v;
        var square = MathF.Sqrt(MathF.Sqrt(u * u + v * v));
        return MathUtils.Lerp(round, square, Squareness) / Radius;
    }

    /// <summary>
    /// The lobe's rise over the land at distance <paramref name="d"/> (in radii, outline wobble already applied):
    /// the sum of every tier's height times its wall step, the top tier cut by <paramref name="crown"/> (Dolomite)
    /// or rounded by the dome (karst), plus the Dolomite's apron. <paramref name="tier"/> is the highest tier whose
    /// top the column stands on (-1 off the base, -2 on the apron).
    /// </summary>
    internal float Rise(RockTowerKind kind, float d, float crown, out int tier)
    {
        tier = -1;
        var rise = 0f;
        var last = TierShare.Length - 1;
        for (var i = 0; i <= last; i++)
        {
            var share = TierShare[i];
            var s = d / share;
            var wall = RockTowerConfig.WallBlocks / (Radius * share);
            var step = 1f - MathUtils.SmoothStep(1f - wall, 1f, s);
            if (step <= 0f) break;
            var height = TierHeight[i];
            if (i == last)
                height *= kind == RockTowerKind.Dolomite
                    ? crown
                    : 1f - RockTowerConfig.KarstDome * (1f - MathF.Sqrt(MathF.Max(0f, 1f - s * s)));
            rise += height * step;
            if (step >= 0.5f) tier = i;
        }

        if (kind != RockTowerKind.Dolomite) return rise;
        var apronTop = RockTowerConfig.ApronHeightShare * TierHeight[0];
        var t = Math.Clamp((d - 1f) / RockTowerConfig.ApronWidth, 0f, 1f);
        var apron = apronTop * (1f - t) * (1f - t);
        if (apron <= rise) return rise;
        if (tier < 0) tier = -2;
        return apron;
    }
}

/// <summary>
/// One accepted rock tower (<see cref="RockTowers"/>): its kind, its lobes and how far its columns reach from its
/// center. Immutable and a pure function of its cell and the seed, so it is safe in the verdict cache.
/// </summary>
internal sealed record RockTowerSite(RockTowerKind Kind, float CenterX, float CenterZ, float Reach, TowerLobe[] Lobes);
