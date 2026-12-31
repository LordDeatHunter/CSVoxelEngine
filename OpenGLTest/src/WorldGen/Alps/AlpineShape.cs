using System;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>One column of a region: its rise over the valley floors, what it wears and whether snow lies on it all
/// year.</summary>
internal readonly record struct AlpineFace(float Rise, CraggySurface Surface, bool Snow);

/// <summary>
/// The shape of an alpine region (<see cref="AlpineSite"/>): broad ridges, each a long even grass slope on one side and on
/// the other a steeper one that ends in bands of cliff under the crest, so all of them tilt the same way; horns stand on the
/// ridges as mountains of their own, wider than they are tall. Every flank gathers its slope from wooded foothills on
/// (<see cref="AlpineProfile"/>), swells into spurs and combes, and is dressed by <see cref="AlpineFlank"/>. The bodies melt
/// into each other where they meet. Pure in the site, the position and the seed.
/// </summary>
internal static class AlpineShape
{
    private static FastNoiseLite _bend = null!;
    private static FastNoiseLite _form = null!;

    // The two flanks of a ridge and of a horn: the grass side and the steep one
    private static readonly AlpineProfile RidgeRamp = new((0.85f, 0.7f), (0.74f, 0.2f), (0.4f, 0f));
    private static readonly AlpineProfile RidgeSteep = new((1.15f, AlpineConfig.RidgeRockShare), (0.72f, 0.17f), (0.4f, 0f));
    private static readonly AlpineProfile HornRamp = new((1.7f, 0.93f), (1.35f, AlpineConfig.HornRampRockShare), (0.8f, 0.17f), (0.4f, 0f));
    private static readonly AlpineProfile HornSteep = new((1.7f, 0.93f), (1.5f, AlpineConfig.HornSteepRockShare), (0.8f, 0.15f), (0.4f, 0f));

    /// <summary>How far from its axis a horn's foot lies at most, in shares of its rise.</summary>
    internal static float HornReach => HornRamp.Reach;

    /// <summary>How far from its crest a ridge's foot lies, in shares of its rise, on the steep side or the other.</summary>
    internal static float RidgeReach(bool steep) => (steep ? RidgeSteep : RidgeRamp).Reach;

    static AlpineShape() => Reseed();

    /// <summary>Builds the noises from the current seed (<see cref="AlpineRegions.Reseed"/>).</summary>
    internal static void Reseed()
    {
        _bend = TerrainNoise.MakeNoise(AlpineConfig.WarpSeedOffset, AlpineConfig.BendFrequency, octaves: 2);
        _form = TerrainNoise.MakeNoise(AlpineConfig.FormSeedOffset, 1f);
    }

    /// <summary>Where column (x, z) lies in the region, its ridges' common bend and the rim's wobble taken in, on land that
    /// carries a <paramref name="held"/> share (0..1) of it: it runs out where the climate ends as it does at its rim.</summary>
    internal static AlpineSpot Locate(AlpineSite site, float x, float z, float held)
    {
        var (bendX, bendZ) = BendAt(x, z);
        var (along, across) = site.FrameOf(x + bendX, z + bendZ);
        var wobble = AlpineConfig.RimWobble * (0.5f + 0.5f * _form.GetNoise(x / 270f, z / 270f));
        return new AlpineSpot(x, z, along, across, MathF.Min(site.EdgeAt(along, across) - wobble, held * AlpineConfig.RidgeRunOut));
    }

    private static (float X, float Z) BendAt(float x, float z) => (AlpineConfig.BendBlocks * _bend.GetNoise(x, z),
        AlpineConfig.BendBlocks * _bend.GetNoise(x + 7001f, z - 7001f));

    /// <summary>The world point that lies at (<paramref name="along"/>, <paramref name="across"/>) with the bend taken
    /// in.</summary>
    internal static (float X, float Z) WorldPoint(AlpineSite site, float along, float across)
    {
        var (toX, toZ) = site.PointAt(along, across);
        var (x, z) = (toX, toZ);
        // The bend is far gentler than one block a block, so this closes in on the point
        for (var i = 0; i < 12; i++)
        {
            var (bendX, bendZ) = BendAt(x, z);
            (x, z) = (toX - bendX, toZ - bendZ);
        }
        return (x, z);
    }

    /// <summary>The valley floors' height at a spot: the region's own level, gently rolling, with next
    /// to nothing of the hills of the <paramref name="land"/> it stands on, and all of them at its rim.</summary>
    internal static float FloorAt(AlpineSite site, in AlpineSpot spot, float land)
    {
        var inside = MathUtils.SmoothStep(0f, AlpineConfig.RidgeRunOut, spot.Edge);
        var keep = MathUtils.Lerp(60f, AlpineConfig.ValleyRelief, inside);
        var roll = AlpineConfig.ValleyRoll * inside * _form.GetNoise(spot.X / 85f - 600f, spot.Z / 85f);
        return MathUtils.Lerp(site.Base, site.Floor, inside) + roll + keep * MathF.Tanh((land - site.Base) / keep);
    }

    /// <summary>The smooth bodies alone at a spot, no band, rib or slab: what a trail is laid out on.</summary>
    internal static AlpineFace SmoothAt(AlpineSite site, in AlpineSpot spot) => Bodies(site, spot, false);

    /// <summary>The finished face at a spot.</summary>
    internal static AlpineFace At(AlpineSite site, in AlpineSpot spot) => Bodies(site, spot, true);

    private static AlpineFace Bodies(AlpineSite site, in AlpineSpot spot, bool dressed)
    {
        var face = default(AlpineFace);
        for (var k = 0; k < site.Ridges.Length; k++) face = Join(face, Ridge(site, k, spot, dressed));
        foreach (var horn in site.Horns)
        {
            face = Join(face, Horn(site, horn, spot, 1f, 0f, dressed));
            var lean = horn.Phase % 2f < 1f ? -1f : 1f;
            face = Join(face, Horn(site, horn, spot, AlpineConfig.ShoulderShare, lean * AlpineConfig.ShoulderAside, dressed));
        }
        // Rounds the feet of the slopes into the valley floor
        const float round = 12f;
        if (face.Rise <= 0f) return new AlpineFace(0f, CraggySurface.Land, false);
        return face with { Rise = face.Rise < round ? face.Rise * face.Rise / (2f * round) : face.Rise - 0.5f * round };
    }

    // Two bodies melt together where they stand about as high, so no crease runs between them
    private static AlpineFace Join(in AlpineFace a, in AlpineFace b)
    {
        if (b.Rise <= 0f) return a;
        if (a.Rise <= 0f) return b;
        const float melt = AlpineConfig.JoinBlocks;
        var near = MathF.Max(0f, melt - MathF.Abs(a.Rise - b.Rise)) / melt;
        var top = a.Rise >= b.Rise ? a : b;
        // Nothing swells where one of them only begins
        return top with { Rise = top.Rise + 0.25f * melt * near * near * MathUtils.SmoothStep(0f, melt, MathF.Min(a.Rise, b.Rise)) };
    }

    private static float RunOut(in AlpineSpot spot) => MathUtils.SmoothStep(20f, AlpineConfig.RidgeRunOut, spot.Edge);

    /// <summary>The smooth crest's rise on ridge <paramref name="k"/> at <paramref name="spot"/>.</summary>
    internal static float CrestAt(AlpineSite site, int k, in AlpineSpot spot)
    {
        var ridge = site.Ridges[k];
        var low = MathUtils.SmoothStep(-0.35f, 0.75f, _form.GetNoise(spot.Along * AlpineConfig.SaddleFrequency, 97.3f * ridge.Salt));
        var share = 1f - AlpineConfig.SaddleCut * low;
        foreach (var horn in site.Horns)
        {
            if (horn.Ridge != k) continue;
            // The crest sags beside a horn, which stands free of it
            share = MathUtils.Lerp(share, 1f - AlpineConfig.HornSaddleCut, MathUtils.SmoothStep(330f, 130f, MathF.Abs(spot.Along - horn.Along)));
        }
        return ridge.Rise * share * RunOut(spot) * ridge.KeptAt(spot.Along, site.HalfLength);
    }

    private static AlpineFace Ridge(AlpineSite site, int k, in AlpineSpot spot, bool dressed)
    {
        var ridge = site.Ridges[k];
        // Past the crest line toward the steep side is positive
        var past = (spot.Across - ridge.Across) * site.WallSide;
        var (steep, down) = (past > 0f, MathF.Abs(past));
        var profile = steep ? RidgeSteep : RidgeRamp;
        if (down > 1.35f * profile.Reach * ridge.Rise) return default;
        var crest = CrestAt(site, k, spot);
        if (crest <= 1f) return default;
        // Spurs reach out between combes, wider apart than any rib
        var spur = 1f + AlpineConfig.SpurShare * _form.GetNoise(spot.Along / AlpineConfig.SpurLength + (steep ? 40f : 0f), 13.9f * ridge.Salt);
        var share = profile.At(down * spur / crest);
        if (share <= 0f) return default;
        var rise = crest * share + FootRoll(spot, share);
        if (!dressed) return new AlpineFace(rise, CraggySurface.Turf, false);
        var face = AlpineFlank.Dress(new AlpinePlace(rise, share, steep ? AlpineConfig.RidgeRockShare : 2f, spot.Along, down,
            spot.Along * AlpineConfig.FluteFrequency, 31.7f * ridge.Salt, 1f, ridge.Salt));
        var tooth = down < AlpineConfig.ToothThickness ? ToothAt(ridge, spot, crest) : 0f;
        return tooth > 1f ? face with { Rise = face.Rise + tooth * (1f - down / AlpineConfig.ToothThickness), Surface = CraggySurface.Bare } : face;
    }

    // The foothills' own knolls and hollows
    private static float FootRoll(in AlpineSpot spot, float share)
    {
        var low = MathUtils.SmoothStep(0f, 0.12f, share) * MathUtils.SmoothStep(0.45f, 0.2f, share);
        return low <= 0f ? 0f : low * AlpineConfig.FootRoll * _form.GetNoise(spot.X / 62f + 300f, spot.Z / 62f);
    }

    private static float ToothAt(in AlpineRidge ridge, in AlpineSpot spot, float crest) =>
        AlpineTurf.Tooth(spot.Along / AlpineConfig.ToothLength, SplitMix64.Hash(ridge.Salt, 77, WorldGenerationConfig.Seed ^ AlpineConfig.Salt),
            AlpineConfig.ToothChance, AlpineConfig.ToothMinRise, AlpineConfig.ToothMaxRise) * MathUtils.SmoothStep(30f, 90f, crest);

    // A horn, or its shoulder: the same mountain at a share of its size, standing aside along the ridge
    private static AlpineFace Horn(AlpineSite site, in AlpineHorn horn, in AlpineSpot spot, float size, float aside, bool dressed)
    {
        var (da, dc) = site.Turned(spot.X - horn.X, spot.Z - horn.Z);
        // Longer along its ridge than across
        da = (da - aside * horn.Rise) / AlpineConfig.HornStretch;
        var distance = MathF.Sqrt(da * da + dc * dc);
        if (distance >= 1.4f * size * horn.Radius) return default;
        var top = size * horn.Rise * RunOut(spot);
        if (top <= 1f) return default;
        // Everything read by bearing holds from the tip to the foot
        var (ca, cc) = distance > 0.01f ? (da / distance, dc / distance) : (1f, 0f);
        // Three broad faces that meet in edges, none like another
        var facet = 1f + AlpineConfig.HornFacets * MathF.Cos(3f * MathF.Atan2(cc, ca) + horn.Phase)
                    + AlpineConfig.SpurShare * _form.GetNoise(1.6f * ca + horn.Phase + 9f * size, 1.6f * cc);
        var steep = MathUtils.SmoothStep(-0.4f, 0.4f, cc * site.WallSide);
        // The very tip is blunt
        const float blunt = 7f;
        var at = (MathF.Sqrt(distance * distance + blunt * blunt) - 0.6f * blunt) * facet / top;
        var share = MathUtils.Lerp(HornRamp.At(at), HornSteep.At(at), steep);
        if (share <= 0f) return default;
        var rise = top * share + FootRoll(spot, share);
        if (!dressed) return new AlpineFace(rise, CraggySurface.Turf, false);
        // The tip breaks into a few points
        if (distance < 26f) rise += 4f * _form.GetNoise(spot.X / 6f, spot.Z / 6f) * MathUtils.SmoothStep(26f, 12f, distance);
        const float ribs = AlpineConfig.HornRibs;
        return AlpineFlank.Dress(new AlpinePlace(rise, share, MathUtils.Lerp(AlpineConfig.HornRampRockShare, AlpineConfig.HornSteepRockShare, steep),
            spot.Along, distance, ribs * ca + horn.Phase, ribs * cc, MathUtils.SmoothStep(4f, 60f, distance), (int)horn.Phase));
    }
}
