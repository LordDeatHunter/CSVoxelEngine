namespace VoxelEngine.WorldGen.Ranges;

/// <summary>A trailed range's flanks as a trail walks them (<see cref="CraggyRanges.SmoothRise"/>).</summary>
internal sealed class CraggyTrailFace(CraggyRangeSite body) : ITrailFace
{
    public float SurfaceAt(float x, float z, out float ground)
    {
        var rise = CraggyRanges.SmoothRise(body, x, z, out var spot);
        ground = body.BaseAt(spot.Along);
        return rise + ground;
    }

    public bool TryFoot(ulong hash, out float x, out float z)
    {
        var along = body.HalfLength * (1.7f * SplitMix64.Unit(hash, 1) - 0.85f);
        var side = SplitMix64.Unit(hash, 2) < 0.5f ? -1f : 1f;
        for (var aside = body.Width * 1.5f; aside > body.Width * 0.4f; aside -= 1.5f)
        {
            // The foot, where the range's own ground begins
            (x, z) = body.CrestPoint(along, side * aside);
            if (CraggyRanges.SmoothRise(body, x, z, out _) >= TrailRangeConfig.StartRise) return true;
        }
        (x, z) = (0f, 0f);
        return false;
    }

    public bool IsWhole(float x, float z) => CraggyRanges.Gate(x, z, CraggyClimate.At(x, z)) >= 1f;
}
