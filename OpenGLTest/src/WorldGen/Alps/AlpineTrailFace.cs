using System;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>The grassy ramp of one ridge of an alpine region as a trail walks it, from the valley to the saddle beside the
/// region's horn.</summary>
internal sealed class AlpineTrailFace(AlpineSite site, int ridge) : ITrailFace
{
    // Blocks the trail keeps from the horn's axis, and how far along the ramp it may range to both sides of the saddle
    private readonly float _saddle = 0.62f * site.Horns[0].Radius;
    private const float Range = 330f;

    // Blocks down the ramp where a walk looks for its foot first: short of the next ridge's talus
    private const float Foot = 158f;

    /// <summary>The height a trail must reach: a little under the crest at the saddle.</summary>
    internal float Goal
    {
        get
        {
            var horn = site.Horns[0];
            var spot = new AlpineSpot(horn.X, horn.Z, horn.Along, horn.Across, MathF.Min(site.EdgeAt(horn.Along, horn.Across) - 0.5f * AlpineConfig.RimWobble, AlpineConfig.RidgeRunOut));
            return site.Floor + 0.84f * AlpineShape.CrestAt(site, ridge, spot);
        }
    }

    public float SurfaceAt(float x, float z, out float ground)
    {
        var spot = AlpineRegions.SpotOn(site, x, z);
        ground = site.Floor;
        return ground + AlpineShape.SmoothAt(site, spot).Rise;
    }

    public bool TryFoot(ulong hash, out float x, out float z)
    {
        var horn = site.Horns[0];
        var side = SplitMix64.Unit(hash, 2) < 0.5f ? -1f : 1f;
        var along = horn.Along + side * (_saddle + Range * SplitMix64.Unit(hash, 1));
        for (var down = Foot; down > 40f; down -= 1.5f)
        {
            (x, z) = AlpineShape.WorldPoint(site, along, horn.Across - site.WallSide * down);
            var surface = SurfaceAt(x, z, out var ground);
            if (surface - ground >= TrailRangeConfig.StartRise && IsWhole(x, z)) return true;
        }
        (x, z) = (0f, 0f);
        return false;
    }

    public bool IsWhole(float x, float z)
    {
        var spot = AlpineRegions.SpotOn(site, x, z);
        var horn = site.Horns[0];
        var past = (spot.Across - site.Ridges[ridge].Across) * site.WallSide;
        var along = MathF.Abs(spot.Along - horn.Along);
        return spot.Edge > 1.2f * AlpineConfig.RimFade && past < -2f && along > _saddle && along < _saddle + Range + 60f;
    }
}
