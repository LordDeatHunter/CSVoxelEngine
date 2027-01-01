using System;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>
/// The open trail up an alpine meadow (<see cref="AlpineSite.Trails"/>) at one column: a level floor worn into the turf, a
/// low bank over it and a gentle one under it, back on the slope within a few blocks. No rock hangs over it, unlike the
/// great ranges' (<see cref="TrailShape"/>).
/// </summary>
internal static class AlpineTrailCut
{
    /// <summary>How far (blocks) from its middle line a trail reshapes the slope.</summary>
    internal const float Reach = 14f;

    internal static CraggyColumn Cut(in CraggyColumn slope, in TrailPoint trail)
    {
        var row = (int)MathF.Floor(trail.Y);
        if (trail.Past <= 0f)
            return slope with
            {
                Target = row + 0.01f, Surface = CraggySurface.Bare, OnLedge = true, TrailRow = row, TrailFloor = TrailFloor.Tread,
            };
        var up = trail.Inward > 0f;
        // The banks rise and fall faster than the slope, so they meet it; slabs in the way are cut down
        var low = row + 0.9f - (up ? 0.2f : 1.7f) * trail.Past;
        var high = row + 0.9f + (up ? 2.2f : 0.1f) * trail.Past;
        var target = Math.Clamp(slope.Target, low, MathF.Max(low, high));
        var eased = MathUtils.Lerp(target, slope.Target, MathUtils.SmoothStep(Reach - 6f, Reach, trail.Distance));
        return slope with { Target = eased, OnLedge = trail.Past < 2f };
    }
}
