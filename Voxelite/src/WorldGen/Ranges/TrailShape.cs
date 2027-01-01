using System;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The rock round a trail (<see cref="RangeTrail"/>) at one column: the level floor, the wall broken back to the flank above
/// it, the shoulder built out under it, the hanging rock over a carved stretch and the odd stone of a rim on the drop side.
/// The roof is part of the column under it down to the flank it grows out of, so nothing hangs loose.
/// </summary>
internal static class TrailShape
{
    private static FastNoiseLite _rough = null!;

    static TrailShape() => Reseed();

    /// <summary>Builds the noise from the current seed (<see cref="TrailRanges.Reseed"/>).</summary>
    internal static void Reseed() => _rough = TerrainNoise.MakeNoise(TrailRangeConfig.RoughSeedOffset, 1f / 8f, octaves: 2);

    /// <summary><paramref name="flank"/>, the range's own column at (x, z), reshaped by the trail near it.</summary>
    internal static CraggyColumn Cut(in CraggyColumn flank, in TrailPoint trail, float x, float z)
    {
        var row = (int)MathF.Floor(trail.Y);
        var hold = 1f - MathUtils.SmoothStep(trail.Half + 1.5f, TrailRangeConfig.ShapeReach * 0.8f, trail.Distance);
        var shaped = flank with
        {
            Fade = MathF.Max(flank.Fade, hold), Hold = hold,
            OnLedge = flank.OnLedge || trail.Past < 4f, Hollow = false,
        };
        var rough = _rough.GetNoise(x, z);
        if (TryRoof(trail, flank.Target, row, rough, out var top, out var roofedTo))
            return shaped with
            {
                // Mid-block, so no rounding on the way takes the column for one another form has raised, and its room stays open
                Target = MathF.Floor(MathF.Min(top, flank.OwnCeiling)) + 0.5f, Surface = CraggySurface.Bare, Hollow = true,
                RoofedTo = roofedTo,
                TrailRow = row, TrailFloor = trail.Past <= 0f ? TrailFloor.Tread : TrailFloor.Fringe,
            };
        // Behind the trail the hanging rock runs on into the wall
        if (top > 0f)
            return shaped with
            {
                Target = MathF.Min(top, flank.OwnCeiling),
                Surface = top > flank.Target ? CraggySurface.Bare : flank.Surface,
                TrailRow = row, TrailFloor = TrailFloor.Wall,
            };
        if (trail.Past <= 0f)
            return shaped with
            {
                Target = row + 0.01f, Surface = CraggySurface.Bare, TrailRow = row, TrailFloor = TrailFloor.Tread,
            };

        var drop = trail.Inward < 0f;
        if (drop && trail.Rim && trail.Past < 1.2f && rough > -0.25f)
        {
            var stone = row + (rough > 0.3f ? 2 : 1);
            return shaped with
            {
                Target = stone + 0.01f, Surface = CraggySurface.Bare, TrailRow = stone, TrailFloor = TrailFloor.Rim,
            };
        }

        // Out from the edge the rock falls away, gently at first on an extruding stretch, and the wall stands up
        var past = MathF.Max(0f, trail.Past + 1.4f * rough * MathUtils.SmoothStep(0.5f, 4f, trail.Past));
        var ease = MathUtils.Lerp(1.7f, 0.6f, trail.Extrude);
        var bend = MathUtils.Lerp(0.1f, 0.12f, trail.Extrude);
        var low = row + 0.9f - ease * past - bend * past * past;
        var wall = drop ? MathUtils.Lerp(0.5f, 0.05f, trail.Carve) : 3.4f;
        var high = trail.Carve > RoofFrom && !drop ? float.MaxValue : row + 0.9f + wall * past;
        var target = Math.Clamp(flank.Target, low, MathF.Max(low, high));
        var cut = target != flank.Target;
        var fringe = trail.Past < 3f && MathF.Abs(target - row) < 3.5f;
        return shaped with
        {
            Target = target, Surface = cut || trail.Past < 1.5f ? CraggySurface.Bare : flank.Surface,
            TrailRow = fringe ? (int)MathF.Floor(target) : 0, TrailFloor = fringe ? TrailFloor.Fringe : TrailFloor.None,
        };
    }

    /// <summary>The noise the trail floors' patches follow (<see cref="TrailPaving"/>), off the rock's own.</summary>
    internal static float PatchNoise(float x, float z) => _rough.GetNoise(0.9f * x + 7001f, 0.9f * z - 7001f);

    // How far a stretch must have gone into the wall before rock hangs over it
    private const float RoofFrom = 0.3f;

    // The rock over a carved stretch: an uneven lip over the drop side, growing back into the wall. False behind the trail,
    // where the column is whole up to top, and with a top of 0 in the open
    private static bool TryRoof(in TrailPoint trail, float flank, int row, float rough, out float top, out int roofedTo)
    {
        top = 0f;
        roofedTo = 0;
        if (trail.Carve <= RoofFrom) return false;
        var share = (trail.Carve - RoofFrom) / (1f - RoofFrom);
        // From the wall's foot at a stretch's ends out to over the drop side's edge in its middle
        var lip = MathUtils.LerpUnclamped(trail.Half + 0.8f, -trail.Half - 0.9f, MathF.Min(1f, 1.5f * share)) + 1.1f * rough;
        if (trail.Inward < lip || trail.Inward <= -trail.Half - 1f) return false;
        var behind = trail.Inward - trail.Half;
        var across = Math.Clamp(trail.Inward / (trail.Half + 1f), -1f, 1f);
        var ceiling = row + TrailRangeConfig.Headroom + (int)(TrailRangeConfig.ArchLift * share * (1f - across * across) + 0.3f);
        // Two to three blocks more rock than it needs, a hump that the flank swallows behind the trail
        var crust = ceiling + TrailRangeConfig.MinRoof + 0.5f + 1.6f * (1f + rough) + 0.35f * MathF.Min(trail.Inward - lip, 5f)
                    - 1.1f * MathF.Max(0f, behind - 1f);
        top = MathF.Max(flank, crust);
        if (behind > 0.7f) return false;
        roofedTo = ceiling;
        return true;
    }
}
