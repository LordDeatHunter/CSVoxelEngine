using System;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>One place on a mountain's smooth flank: its rise over the valley floors and that as a share of the whole
/// mountain's (0..1), the share its rock begins at, the blocks along the contour and down from the crest, the point the ribs
/// and bands are read at (it runs along the contour and closes round a horn), how far the ribs stand out there (0..1) and what tells the mountain apart.</summary>
internal readonly record struct AlpinePlace(float Rise, float Share, float RockFrom, float Along, float Down, float RibX, float RibY,
    float Ribs, int Salt);

/// <summary>
/// Dresses the smooth flank of an alpine mountain (<see cref="AlpineShape"/>). Its rock breaks into sheer bands with ledges
/// between them, cut by ribs and gullies, each band ending somewhere along the face, so no side is one wall; rubble fans out
/// of the gullies onto the long slope below, which wears the high turf (<see cref="AlpineTurf"/>) down to its foot. Pure in
/// the place and the seed.
/// </summary>
internal static class AlpineFlank
{
    private static FastNoiseLite _flute = null!;
    private static FastNoiseLite _fan = null!;

    static AlpineFlank() => Reseed();

    /// <summary>Builds the noises from the current seed (<see cref="AlpineRegions.Reseed"/>).</summary>
    internal static void Reseed()
    {
        _flute = TerrainNoise.MakeNoise(AlpineConfig.FluteSeedOffset, 1f);
        _fan = TerrainNoise.MakeNoise(AlpineConfig.FormSeedOffset, 1f);
    }

    internal static AlpineFace Dress(in AlpinePlace at)
    {
        // Ribs that close round a horn grow in from its tip
        var flute = FluteAt(at.RibX, at.RibY) * at.Ribs;
        var rock = MathUtils.SmoothStep(at.RockFrom - 0.03f, at.RockFrom + 0.09f, at.Share);
        if (rock <= 0f) return Slope(at, flute);

        // A gully lies behind the ribs beside it, all the way down the rock
        var rise = at.Rise - AlpineConfig.FluteRise * flute * rock;
        var (step, ledge) = Band(at, rise);
        rise += step * rock;
        var hollow = _fan.GetNoise(at.Along / 34f + 900f, at.Rise / 30f + at.Salt);
        var snow = rise > AlpineConfig.SnowRise && (ledge || flute > 0.35f) && hollow > 0.18f;
        if (rock < 0.45f) return Slope(at, flute) with { Rise = rise, Snow = snow };
        // Grass holds on the ledges a good way up, then only stones do
        if (ledge) return new AlpineFace(rise, at.Share < AlpineConfig.LedgeTurfShare + 0.12f * hollow ? CraggySurface.Turf : CraggySurface.Bare, snow);
        return new AlpineFace(rise, flute < AlpineConfig.PaleRib ? CraggySurface.Pale : CraggySurface.Bare, snow);
    }

    // The long slope under the rock: turf, with rubble in fans under the gullies
    private static AlpineFace Slope(in AlpinePlace at, float flute)
    {
        var under = at.RockFrom - at.Share;
        if (under < AlpineConfig.FanShare)
        {
            var fan = _fan.GetNoise(at.Along / 26f, at.Down / 70f + 50f * at.Salt);
            if (0.5f - 1.5f * under / AlpineConfig.FanShare + 0.6f * fan + 0.35f * flute > 0f)
                return new AlpineFace(at.Rise, CraggySurface.Loose, false);
        }
        var turf = AlpineTurf.At(at.Along, at.Down, at.Share * MathF.Min(1f, at.Rise / 60f), at.Salt);
        // Slabs grow in from the foot, where the slope is a meadow, and stay under the crest line
        var lift = turf.Lift * MathUtils.SmoothStep(20f, 45f, at.Rise) * MathUtils.SmoothStep(0.97f, 0.82f, at.Share);
        return new AlpineFace(at.Rise + lift, at.Rise < 20f ? CraggySurface.Turf : turf.Surface, false);
    }

    // How far a band of cliff moves the rock at this height off the even flank, and whether it is the ledge under one
    private static (float Step, bool Ledge) Band(in AlpinePlace at, float rise)
    {
        var (x, y) = (at.RibX * 0.14f, at.RibY * 0.14f);
        var height = (rise + 15f * _flute.GetNoise(x + 70f, y)) / AlpineConfig.BandSpacing + 0.37f * at.Salt;
        var band = MathF.Floor(height);
        var into = height - band;
        const float ledge = AlpineConfig.LedgeShare;
        var stepped = into < ledge ? AlpineConfig.LedgeRise * into / ledge
            : AlpineConfig.LedgeRise + (1f - AlpineConfig.LedgeRise) * (into - ledge) / (1f - ledge);
        // Every band gives out somewhere along the face, where a buttress or a gully leads through
        var whole = MathUtils.SmoothStep(-0.45f, 0.05f, _flute.GetNoise(1.7f * x + 9.1f * band, 1.7f * y - 5f * band));
        return ((stepped - into) * AlpineConfig.BandSpacing * whole, into < ledge && whole > 0.5f);
    }

    // -1..1 across the ribs (low) and gullies (high): broad buttresses, each cut into finer ones
    private static float FluteAt(float x, float y) => Math.Clamp(1.1f - 2.2f * MathF.Abs(_flute.GetNoise(0.62f * x, 0.62f * y))
        - 0.9f * MathF.Abs(_flute.GetNoise(2.1f * x, 2.1f * y + 40f)), -1f, 1f);
}
