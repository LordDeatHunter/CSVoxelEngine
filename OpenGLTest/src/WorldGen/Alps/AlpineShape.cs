using System;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>What part of an alpine region a column belongs to.</summary>
internal enum AlpineZone : byte
{
    Valley,

    /// <summary>The grassy side of a ridge.</summary>
    Ramp,

    /// <summary>Its sheer side.</summary>
    Wall,

    /// <summary>The rubble at a wall's foot.</summary>
    Talus,

    Horn,
}

/// <summary>One column of a region: its rise over the valley floors, the part it belongs to, what it wears and whether snow
/// lies on it all year. <c>Share</c> is the way up the part, 0 at its foot and 1 at its top.</summary>
internal readonly record struct AlpineFace(float Rise, AlpineZone Zone, float Share, CraggySurface Surface, bool Snow);

/// <summary>
/// The shape of an alpine region (<see cref="AlpineSite"/>): every ridge a long even ramp on one side, steepest under the
/// crest, and a sheer wall with a talus foot on the other, so all of them tilt the same way; the crest line runs over saddles
/// and shark teeth; horns stand on the ridges, sweeping up ever steeper to a point. Ribs and gullies run down every wall and
/// round every horn from its top to its foot. The highest form owns a column. Pure in the site, the position and the seed.
/// </summary>
internal static class AlpineShape
{
    private static FastNoiseLite _bend = null!;
    private static FastNoiseLite _form = null!;
    private static FastNoiseLite _flute = null!;

    static AlpineShape() => Reseed();

    /// <summary>Builds the noises from the current seed (<see cref="AlpineRegions.Reseed"/>).</summary>
    internal static void Reseed()
    {
        _bend = TerrainNoise.MakeNoise(AlpineConfig.WarpSeedOffset, AlpineConfig.BendFrequency, octaves: 2);
        _form = TerrainNoise.MakeNoise(AlpineConfig.FormSeedOffset, 1f);
        _flute = TerrainNoise.MakeNoise(AlpineConfig.FluteSeedOffset, 1f);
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

    /// <summary>The smooth ridges alone at a spot, no horn, rib, fin or tooth: what a trail is laid out on.</summary>
    internal static AlpineFace SmoothAt(AlpineSite site, in AlpineSpot spot) => Settle(Ridges(site, spot, false));

    /// <summary>The finished face at a spot.</summary>
    internal static AlpineFace At(AlpineSite site, in AlpineSpot spot)
    {
        var face = Ridges(site, spot, true);
        foreach (var horn in site.Horns)
            if (Horn(site, horn, spot, face.Rise) is { } on) face = on;
        return Settle(face);
    }

    // Rounds the feet of the slopes into the valley floor
    private static AlpineFace Settle(in AlpineFace face)
    {
        const float round = 12f;
        if (face.Rise <= 0f) return new AlpineFace(0f, AlpineZone.Valley, 0f, CraggySurface.Land, false);
        return face with { Rise = face.Rise < round ? face.Rise * face.Rise / (2f * round) : face.Rise - 0.5f * round };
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
            share = MathUtils.Lerp(share, 1f - AlpineConfig.HornSaddleCut, MathUtils.SmoothStep(210f, 70f, MathF.Abs(spot.Along - horn.Along)));
        }
        return ridge.Rise * share * RunOut(spot);
    }

    private static AlpineFace Ridges(AlpineSite site, in AlpineSpot spot, bool dressed)
    {
        var best = default(AlpineFace);
        for (var k = 0; k < site.Ridges.Length; k++)
        {
            var ridge = site.Ridges[k];
            // Past the crest line toward the wall is positive
            var past = (spot.Across - ridge.Across) * site.WallSide;
            if (past is < -240f or > 190f) continue;
            var crest = CrestAt(site, k, spot);
            if (crest <= best.Rise) continue;
            var face = past <= 0f ? Ramp(ridge, spot, -past, crest, dressed) : Wall(ridge, spot, past, crest, dressed);
            if (face.Rise > best.Rise) best = face;
        }
        return best;
    }

    private static AlpineFace Ramp(in AlpineRidge ridge, in AlpineSpot spot, float down, float crest, bool dressed)
    {
        var share = 1f - down * AlpineConfig.RampGrade / crest;
        if (share <= 0f) return default;
        var rise = crest * MathF.Pow(share, AlpineConfig.RampBow);
        if (!dressed) return new AlpineFace(rise, AlpineZone.Ramp, share, CraggySurface.Turf, false);
        var tooth = ToothAt(ridge, spot, crest);
        if (down < AlpineConfig.ToothThickness && tooth > 1f)
            return new AlpineFace(rise + tooth * (1f - 0.3f * down / AlpineConfig.ToothThickness), AlpineZone.Ramp, share, CraggySurface.Bare, false);
        var turf = AlpineTurf.At(spot.Along, down, share * MathF.Min(1f, crest / 110f), ridge.Salt);
        // Fins grow in from the foot, where the ramp is a meadow
        var lift = turf.Lift * MathUtils.SmoothStep(8f, 30f, rise);
        var surface = rise < 9f ? CraggySurface.Turf : turf.Surface;
        return new AlpineFace(rise + lift, AlpineZone.Ramp, share, surface, false);
    }

    private static float ToothAt(in AlpineRidge ridge, in AlpineSpot spot, float crest) =>
        AlpineTurf.Tooth(spot.Along / AlpineConfig.ToothLength, SplitMix64.Hash(ridge.Salt, 77, WorldGenerationConfig.Seed ^ AlpineConfig.Salt),
            AlpineConfig.ToothChance, AlpineConfig.ToothMinRise, AlpineConfig.ToothMaxRise) * MathUtils.SmoothStep(30f, 90f, crest);

    private static AlpineFace Wall(in AlpineRidge ridge, in AlpineSpot spot, float past, float crest, bool dressed)
    {
        var top = crest;
        var flute = 0f;
        if (dressed)
        {
            top += ToothAt(ridge, spot, crest);
            flute = FluteAt(spot.Along * AlpineConfig.FluteFrequency, 31.7f * ridge.Salt);
            // A gully lies behind the ribs beside it all the way down
            past += AlpineConfig.FluteBlocks * flute * MathUtils.SmoothStep(0f, 18f, past);
        }
        var foot = crest * AlpineConfig.TalusShare;
        var wall = (top - foot) / AlpineConfig.WallGrade;
        if (past < wall)
        {
            var up = 1f - past / wall;
            // Steepest at the top, easing onto the talus
            var rise = foot + (top - foot) * MathF.Pow(up, 1.25f);
            return new AlpineFace(rise, AlpineZone.Wall, up, flute < AlpineConfig.PaleRib ? CraggySurface.Pale : CraggySurface.Bare, false);
        }
        var below = past - wall;
        var talus = foot - below * AlpineConfig.TalusGrade;
        if (talus <= 0f) return default;
        var share = talus / foot;
        if (!dressed) return new AlpineFace(talus, AlpineZone.Talus, share, CraggySurface.Loose, false);
        var fan = _form.GetNoise(spot.Along / 24f, below / 60f + 50f * ridge.Salt);
        // The rubble runs down in fans from the gullies and turf climbs between them
        var loose = 1.5f * share - 0.72f + 0.55f * fan + 0.3f * flute;
        var snow = foot > 26f && share > 0.45f && 0.8f * share + 0.6f * _form.GetNoise(spot.Along / 60f, 400f + ridge.Salt) + 0.2f * fan > 0.7f;
        return new AlpineFace(talus, AlpineZone.Talus, share, loose > 0f ? CraggySurface.Loose : CraggySurface.Turf, snow);
    }

    // -1..1 across the ribs (low) and gullies (high) at a place along a face: broad buttresses, each cut into finer ones
    private static float FluteAt(float at, float own) =>
        Math.Clamp(1.1f - 2.2f * MathF.Abs(_flute.GetNoise(at * 0.62f, own)) - 0.9f * MathF.Abs(_flute.GetNoise(at * 2.1f, own + 40f)), -1f, 1f);

    // Whether last winter's snow lies on in the gullies here
    private static bool SnowPatch(in AlpineSpot spot, float rise) =>
        _form.GetNoise(spot.Along / 34f + 900f, rise / 46f + spot.Across / 90f) > 0.24f;

    // A horn's peak, or the shoulder that leans against it along the ridge: whichever stands higher
    private static AlpineFace? Horn(AlpineSite site, in AlpineHorn horn, in AlpineSpot spot, float ground)
    {
        var (da, dc) = site.Turned(spot.X - horn.X, spot.Z - horn.Z);
        if (da * da + dc * dc >= 1.6f * horn.Radius * horn.Radius) return null;
        var run = RunOut(spot);
        var peak = Peak(site, horn, spot, da, dc, horn.Radius, horn.Rise * run);
        var lean = horn.Phase % 2f < 1f ? -1f : 1f;
        var shoulder = Peak(site, horn, spot, da - lean * AlpineConfig.ShoulderAside * horn.Radius, dc,
            AlpineConfig.ShoulderShare * horn.Radius, AlpineConfig.ShoulderShare * horn.Rise * run);
        var face = shoulder.Rise > peak.Rise ? shoulder : peak;
        return face.Rise > ground ? face : null;
    }

    private static AlpineFace Peak(AlpineSite site, in AlpineHorn horn, in AlpineSpot spot, float da, float dc, float radius, float top)
    {
        var distance = MathF.Sqrt(da * da + dc * dc);
        // The ribs keep their bearing from the tip to the foot
        var (ca, cc) = distance > 0.01f ? (da / distance, dc / distance) : (1f, 0f);
        const float ribs = AlpineConfig.HornRibs;
        var broad = 0.72f - 1.9f * MathF.Abs(_flute.GetNoise(ca * ribs + horn.Phase, cc * ribs));
        var flute = broad - 0.8f * MathF.Abs(_flute.GetNoise(ca * ribs * 2.7f, cc * ribs * 2.7f + horn.Phase));
        // Three broad faces that meet in edges, none like another
        var facet = 1f + AlpineConfig.HornFacets * MathF.Cos(3f * MathF.Atan2(cc, ca) + horn.Phase)
                    + 0.8f * AlpineConfig.HornFacets * _form.GetNoise(1.4f * ca + horn.Phase, 1.4f * cc);
        // A little shorter toward the wall than along the ridge, so its face there is a cliff
        var wallward = MathF.Max(0f, cc * site.WallSide);
        // The tip breaks into a few points
        if (distance < 26f) top += 9f * _form.GetNoise(spot.X / 5f, spot.Z / 5f) * MathUtils.SmoothStep(26f, 12f, distance);
        var share = 1f - (distance * facet * (1f + 0.3f * wallward) + (2.5f + AlpineConfig.HornRibShare * MathF.Min(distance, 60f)) * flute) / radius;
        if (share <= 0f) return default;
        share = MathF.Min(share, 1f);
        var rise = top * MathF.Pow(share, AlpineConfig.HornBow);
        // Beds of rock break the flutes into steps here and there
        rise += 3.4f * _form.GetNoise(spot.Along / 13f, rise / 8f + horn.Phase) * MathUtils.SmoothStep(4f, 16f, distance);
        // Tongues of turf climb the gullies on the ramps' side a little way
        var green = wallward <= 0f && flute > 0.12f && share < 0.44f + 0.1f * flute;
        var snow = !green && flute > 0f && share < 0.62f && wallward > 0f && rise > AlpineConfig.SnowRise && SnowPatch(spot, rise);
        return new AlpineFace(rise, AlpineZone.Horn, share, green ? CraggySurface.Turf
            : broad < AlpineConfig.PaleRib ? CraggySurface.Pale : CraggySurface.Bare, snow);
    }
}
