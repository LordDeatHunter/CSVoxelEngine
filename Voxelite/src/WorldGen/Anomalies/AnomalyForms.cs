using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>
/// Builds the one big form of an anomaly of each kind round a site's center (<see cref="AnomalySites"/>), from the
/// shared shapes (<see cref="SweptForm"/>, <see cref="FloatingRock"/>, <see cref="TiltedSlab"/>,
/// <see cref="HollowDome"/>) and the heightmap cuts (<see cref="SinkholeCut"/>, <see cref="SlotCut"/>). Each builder reads
/// only the column functions (<see cref="TerrainGenerator.LandHeightAt"/>, the water and ocean weights), never
/// <see cref="Chunks.ColumnCache"/>, and returns null when the ground there cannot hold the form (too flat for a ledge,
/// no hill for a slot, too uneven for a hollow hill, water in the way). A pure function of the center and the hash.
/// </summary>
internal static class AnomalyForms
{
    /// <summary>The farthest any cell of a site lies from its center.</summary>
    internal static readonly int Reach = (int)MathF.Ceiling(MathF.Max(MathF.Max(MathF.Max(
        AnomalyConfig.IslandSpread + AnomalyConfig.IslandMaxRadius * (1f + FloatingRock.LobeAmplitude),
        AnomalyConfig.LedgeMaxHalfLength + AnomalyConfig.LedgeMaxHalfWidth + AnomalyConfig.LedgeMaxHalfThickness),
        MathF.Max(AnomalyConfig.SlotMaxLength * 0.5f + AnomalyConfig.SlotWander + AnomalyConfig.SlotMaxHalfWidth * 1.3f + 12f,
            AnomalyConfig.SinkholeMaxRadius * (1f + AnomalyConfig.SinkholeWallWobble) * AnomalyConfig.SinkholeSlumpRadii)),
        MathF.Max(AnomalyConfig.HollowMaxRadius * (1f + HollowDome.LobeAmplitude),
            MathF.Max(AnomalyConfig.MushroomSpread + AnomalyConfig.MushroomMaxCapRadius * (1f + FloatingRock.LobeAmplitude),
                AnomalyConfig.NeedleSpread + AnomalyConfig.NeedleMaxLeanShare * AnomalyConfig.NeedleMaxHeight
                + AnomalyConfig.NeedleMaxRadius * 2f * (1f + SpireConfig.LobeAmplitude + SpireConfig.LedgeJitter))))) + 3;

    private static int Ceiling => (int)WorldGenerationConfig.DynamicReliefCeilingHeight - AnomalyConfig.CeilingClearance;

    // A form's band starts at its column's ground, and the band holds 128 cells
    private const int BandRoom = 120;

    private static float Ground(float x, float z) => TerrainGenerator.LandHeightAt(x, z);

    // Whether a form may stand at (x, z): dry land (or on a coast the shallow sea) that no ravine or canyon cuts, since
    // the forms are measured on the land height
    private static bool Dry(float x, float z, bool coast) =>
        TerrainGenerator.SurfaceWaterWeight(x, z) <= 0f
        && (coast ? Ground(x, z) >= WorldGenerationConfig.SeaLevel - AnomalyConfig.CoastMaxDepth
            : TerrainGenerator.BiomeAt(x, z) != Biome.Ocean)
        && TerrainGenerator.CutDepthAt(x, z) == 0;

    /// <summary>The k-th spot of a scatter round the center within <paramref name="spread"/>, and its own hash.</summary>
    private static (float X, float Z, ulong Hash) Spot(float cx, float cz, ulong hash, int k, float spread)
    {
        var formHash = SplitMix64.Mix(hash + (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
        if (k == 0) return (MathF.Floor(cx) + 0.5f, MathF.Floor(cz) + 0.5f, formHash);
        var (sin, cos) = MathF.SinCos(SplitMix64.Unit(formHash, 0) * MathF.Tau);
        var r = spread * MathF.Sqrt(MathUtils.Lerp(0.15f, 1f, SplitMix64.Unit(formHash, 1)));
        return (MathF.Floor(cx + cos * r) + 0.5f, MathF.Floor(cz + sin * r) + 0.5f, formHash);
    }

    private static float Roll(ulong hash, int index, float min, float max) =>
        MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));

    /// <summary>One big grass-topped earth island hovering over the land (or a shallow coast) and up to two lesser ones.</summary>
    internal static AnomalySite? FloatingIsland(float cx, float cz, ulong hash, bool coast, bool bare)
    {
        var count = 1 + (SplitMix64.Unit(hash, 10) < 0.6f ? 1 : 0) + (SplitMix64.Unit(hash, 11) < 0.25f ? 1 : 0);
        var main = Roll(hash, 12, AnomalyConfig.IslandMinRadius, AnomalyConfig.IslandMaxRadius);
        var rocks = new List<FloatingRock>(count);
        for (var k = 0; k < count; k++)
        {
            var (x, z, h) = Spot(cx, cz, hash, k, AnomalyConfig.IslandSpread);
            if (!Dry(x, z, coast)) continue;
            var radius = k == 0 ? main : main * AnomalyConfig.IslandSatelliteShare * Roll(h, 2, 0.8f, 1.15f);
            var keel = Roll(h, 3, AnomalyConfig.IslandMinKeelShare, AnomalyConfig.IslandMaxKeelShare);
            var hover = Roll(h, 4, AnomalyConfig.IslandMinHover, AnomalyConfig.IslandMaxHover);
            // Over the sea the island hovers over the water, not the floor
            var ground = MathF.Max(MaxGroundUnder(x, z, radius), coast ? WorldGenerationConfig.SeaLevel : float.MinValue);
            var rock = new FloatingRock(x, (int)MathF.Ceiling(ground + hover + radius * keel), z, radius,
                AnomalyConfig.IslandDomeShare, keel, h);
            if (rock.Top > Ceiling || rock.Top - MinGroundUnder(x, z, radius) > BandRoom) continue;
            rocks.Add(rock);
        }
        return rocks.Count == 0 || rocks[0].Radius < main ? null
            : new AnomalySite(AnomalyKind.FloatingIsland, cx, cz, bare, rocks: rocks.ToArray());
    }

    /// <summary>
    /// One giant thick ledge cantilevered off a slope: its long axis points down the steepest of eight headings, its back
    /// is buried in the hill and its front juts over at least <see cref="AnomalyConfig.LedgeMinGap"/> of air.
    /// </summary>
    internal static AnomalySite? Overhang(float cx, float cz, ulong hash)
    {
        var halfLength = Roll(hash, 10, AnomalyConfig.LedgeMinHalfLength, AnomalyConfig.LedgeMaxHalfLength);
        var halfWidth = Roll(hash, 11, AnomalyConfig.LedgeMinHalfWidth, AnomalyConfig.LedgeMaxHalfWidth);
        var halfThickness = Roll(hash, 12, AnomalyConfig.LedgeMinHalfThickness, AnomalyConfig.LedgeMaxHalfThickness);
        var pitch = Roll(hash, 13, AnomalyConfig.LedgeMinPitch, AnomalyConfig.LedgeMaxPitch);
        var ground = Ground(cx, cz);
        var reach = halfLength * 0.8f;
        var best = -1;
        var bestDrop = 0f;
        for (var k = 0; k < 8; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 8f);
            var drop = ground - Ground(cx + c * reach, cz + s * reach);
            if (drop <= bestDrop) continue;
            bestDrop = drop;
            best = k;
        }
        if (best < 0 || bestDrop < AnomalyConfig.LedgeMinDrop) return null;
        var yaw = best * MathF.Tau / 8f + (SplitMix64.Unit(hash, 14) - 0.5f) * 0.4f;
        var (sy, cyaw) = MathF.SinCos(yaw);
        var centerY = ground + halfThickness * 0.3f + Roll(hash, 15, 0f, 2f);
        var rise = MathF.Sin(pitch) * reach;
        // The back end's top under the hill behind, the front's underside a gap over the ground ahead
        if (Ground(cx - cyaw * reach, cz - sy * reach) < centerY - rise + halfThickness) return null;
        if (Ground(cx + cyaw * reach, cz + sy * reach) + AnomalyConfig.LedgeMinGap > centerY + rise - halfThickness)
            return null;
        if (!Dry(cx + cyaw * reach, cz + sy * reach, coast: false)) return null;
        var slab = new TiltedSlab(cx, centerY, cz, yaw, pitch, halfLength, halfWidth, halfThickness, AnomalyConfig.LedgeJag,
            hash);
        return slab.Bounds.MaxY > Ceiling ? null
            : new AnomalySite(AnomalyKind.Overhang, cx, cz, bare: false, slabs: [slab]);
    }

    /// <summary>A cluster of sheer, skinny, near-straight dirt-and-stone posts.</summary>
    internal static AnomalySite? Pillars(float cx, float cz, ulong hash)
    {
        var count = AnomalyConfig.PillarMinCount
                    + (int)(SplitMix64.Unit(hash, 10) * (AnomalyConfig.PillarMaxCount - AnomalyConfig.PillarMinCount + 1));
        var stems = new List<SweptForm>(count);
        for (var k = 0; k < count; k++)
        {
            var (x, z, h) = Spot(cx, cz, hash, k, AnomalyConfig.PillarSpread);
            if (!Dry(x, z, coast: false)) continue;
            var ground = (int)MathF.Floor(Ground(x, z));
            var radius = Roll(h, 3, AnomalyConfig.PillarMinRadius, AnomalyConfig.PillarMaxRadius);
            // On a slope the post rises its whole height over the highest ground round its foot, never buried in it
            var rise = (int)MathF.Ceiling(MaxGroundUnder(x, z, radius * 1.6f + 4f)) - ground;
            var height = Math.Min((int)Roll(h, 2, AnomalyConfig.PillarMinHeight, AnomalyConfig.PillarMaxHeight) + rise,
                Math.Min(Ceiling, ground + BandRoom) - ground);
            if (height - rise < AnomalyConfig.PillarMinHeight || rise > AnomalyConfig.PillarMaxHeight / 2) continue;
            var (sin, cos) = MathF.SinCos(SplitMix64.Unit(h, 4) * MathF.Tau);
            var lean = Roll(h, 5, 0f, 1.5f);
            stems.Add(new SweptForm(x, z, ground - 1, height, cos * lean, sin * lean, Curve: 1f, BaseRadius: radius,
                TipRadius: MathF.Max(1.1f, radius * 0.75f), Taper: 0.6f, Skirt: 0.3f, AxisX: cos, AxisZ: sin, BaseStretch: 1f,
                Stretch: 1.15f, Hash: h));
        }
        return stems.Count < AnomalyConfig.PillarMinCount ? null
            : new AnomalySite(AnomalyKind.Pillars, cx, cz, bare: false, stems: stems.ToArray());
    }

    /// <summary>A sky-high stone needle rising out of a skirted foot, with up to two lesser ones beside it.</summary>
    internal static AnomalySite? Needle(float cx, float cz, ulong hash, bool coast)
    {
        var count = 1 + (SplitMix64.Unit(hash, 10) < 0.5f ? 1 : 0) + (SplitMix64.Unit(hash, 11) < 0.25f ? 1 : 0);
        var stems = new List<SweptForm>(count);
        for (var k = 0; k < count; k++)
        {
            var (x, z, h) = Spot(cx, cz, hash, k, AnomalyConfig.NeedleSpread);
            if (!Dry(x, z, coast)) continue;
            var ground = (int)MathF.Floor(Ground(x, z));
            var roll = MathF.Pow(SplitMix64.Unit(h, 2), 0.7f);
            var height = (int)(MathUtils.Lerp(AnomalyConfig.NeedleMinHeight, AnomalyConfig.NeedleMaxHeight, roll)
                               * (k == 0 ? 1f : Roll(h, 3, 0.4f, 0.65f)));
            height = Math.Min(height, Math.Min(Ceiling, ground + BandRoom) - ground);
            if (k == 0 && height < AnomalyConfig.NeedleMinHeight * 0.75f) return null;
            if (height < 16) continue;
            var radius = Roll(h, 4, AnomalyConfig.NeedleMinRadius, AnomalyConfig.NeedleMaxRadius) * (k == 0 ? 1f : 0.6f);
            var (sin, cos) = MathF.SinCos(SplitMix64.Unit(h, 5) * MathF.Tau);
            var lean = AnomalyConfig.NeedleMaxLeanShare * height * SplitMix64.Unit(h, 6);
            stems.Add(new SweptForm(x, z, ground - 2, height, cos * lean, sin * lean, Curve: 1.6f, BaseRadius: radius,
                TipRadius: 1.1f, Taper: 1.25f, Skirt: 0.9f, AxisX: cos, AxisZ: sin, BaseStretch: 1f, Stretch: 1.3f, Hash: h));
        }
        return stems.Count == 0 ? null
            : new AnomalySite(AnomalyKind.Needle, cx, cz, bare: true, stems: stems.ToArray());
    }

    /// <summary>A sheer shaft punched deep into ground that is level enough round its mouth and dry all round.</summary>
    internal static AnomalySite? Sinkhole(float cx, float cz, ulong hash, bool bare)
    {
        var radius = Roll(hash, 10, AnomalyConfig.SinkholeMinRadius, AnomalyConfig.SinkholeMaxRadius);
        var depth = Roll(hash, 11, AnomalyConfig.SinkholeMinDepth, AnomalyConfig.SinkholeMaxDepth);
        var ground = (int)MathF.Floor(Ground(cx, cz));
        var floor = Math.Max(ground - (int)depth, AnomalyConfig.SinkholeMinFloorY);
        if (ground - floor < AnomalyConfig.SinkholeMinDepth * 0.75f) return null;
        var ring = radius * (1f + AnomalyConfig.SinkholeWallWobble) * AnomalyConfig.SinkholeSlumpRadii + 4f;
        for (var k = 0; k < 12; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 12f);
            float x = cx + c * ring, z = cz + s * ring;
            if (!Dry(x, z, coast: false) || MathF.Abs(Ground(x, z) - ground) > 12f) return null;
        }
        var cut = new SinkholeCut(cx, cz, radius, ground, floor, SplitMix64.Unit(hash, 12) * MathF.Tau,
            SplitMix64.Unit(hash, 13) * MathF.Tau, Desert: bare);
        return new AnomalySite(AnomalyKind.Sinkhole, cx, cz, bare, sinkhole: cut);
    }

    /// <summary>
    /// A narrow slot cut clean through a hill along the first of four headings whose middle stands at least
    /// <see cref="AnomalyConfig.SlotMinHill"/> over both ends; most are spanned by a natural bridge.
    /// </summary>
    internal static AnomalySite? SlotCanyon(float cx, float cz, ulong hash, bool bare)
    {
        var length = Roll(hash, 10, AnomalyConfig.SlotMinLength, AnomalyConfig.SlotMaxLength);
        var halfWidth = Roll(hash, 11, AnomalyConfig.SlotMinHalfWidth, AnomalyConfig.SlotMaxHalfWidth);
        var angle0 = SplitMix64.Unit(hash, 12) * MathF.PI;
        for (var k = 0; k < 4; k++)
        {
            var (dz, dx) = MathF.SinCos(angle0 + k * MathF.PI / 4f);
            float sx = cx - dx * length * 0.5f, sz = cz - dz * length * 0.5f;
            float ex = cx + dx * length * 0.5f, ez = cz + dz * length * 0.5f;
            var start = Ground(sx, sz);
            var end = Ground(ex, ez);
            if (MathF.Min(start, end) < WorldGenerationConfig.SeaLevel + 3) continue;
            var hill = MathF.Max(Ground(cx, cz), MathF.Max(Ground(cx - dx * length * 0.2f, cz - dz * length * 0.2f),
                Ground(cx + dx * length * 0.2f, cz + dz * length * 0.2f)));
            if (hill - MathF.Max(start, end) < AnomalyConfig.SlotMinHill) continue;
            var slot = new SlotCut(sx, sz, dx, dz, length, halfWidth, (int)MathF.Floor(start) - 1, (int)MathF.Floor(end) - 1,
                SplitMix64.Unit(hash, 13) * MathF.Tau);
            if (!SlotIsDry(slot)) continue;
            TiltedSlab[]? bridge = SplitMix64.Unit(hash, 14) < AnomalyConfig.SlotBridgeChance && Bridge(slot, hash) is { } b
                ? [b] : null;
            return new AnomalySite(AnomalyKind.SlotCanyon, cx, cz, bare, slabs: bridge, slot: slot);
        }
        return null;
    }

    private static bool SlotIsDry(in SlotCut slot)
    {
        for (var k = 0; k <= 8; k++)
        {
            var (x, z) = slot.CenterAt(k / 8f);
            if (!Dry(x, z, coast: false)) return false;
        }
        return true;
    }

    // A natural bridge across the slot somewhere along its middle: a level slab spanning both walls, its top a little
    // under the lower rim and its underside well over the floor
    private static TiltedSlab? Bridge(in SlotCut slot, ulong hash)
    {
        var t = Roll(hash, 15, 0.35f, 0.65f);
        var (bx, bz) = slot.CenterAt(t);
        var (ax, az) = slot.CenterAt(t + 0.01f);
        var yaw = MathF.Atan2(az - bz, ax - bx) + MathF.PI * 0.5f;
        var (sy, cy) = MathF.SinCos(yaw);
        var span = slot.HalfWidth * 1.3f + 5f;
        var rim = MathF.Min(Ground(bx + cy * span, bz + sy * span), Ground(bx - cy * span, bz - sy * span));
        var halfThickness = Roll(hash, 16, 1.5f, 2.2f);
        var centerY = rim - halfThickness - 1f - Roll(hash, 17, 0f, 4f);
        if (centerY - halfThickness - slot.FloorAt(t) < AnomalyConfig.SlotBridgeHeadroom) return null;
        return new TiltedSlab(bx, centerY, bz, yaw, 0f, span, Roll(hash, 18, 1.6f, 2.6f), halfThickness, 0.15f, hash);
    }

    /// <summary>Rocks of a wide flat cap on a narrow stem, alone or a small group.</summary>
    internal static AnomalySite? MushroomRock(float cx, float cz, ulong hash, bool bare)
    {
        var count = AnomalyConfig.MushroomMinCount
                    + (int)(SplitMix64.Unit(hash, 10) * (AnomalyConfig.MushroomMaxCount - AnomalyConfig.MushroomMinCount + 1));
        var stems = new List<SweptForm>(count);
        var caps = new List<FloatingRock>(count);
        for (var k = 0; k < count; k++)
        {
            var (x, z, h) = Spot(cx, cz, hash, k, AnomalyConfig.MushroomSpread);
            if (!Dry(x, z, coast: false)) continue;
            var ground = (int)MathF.Floor(Ground(x, z));
            var stemRadius = Roll(h, 3, AnomalyConfig.MushroomMinStemRadius, AnomalyConfig.MushroomMaxStemRadius);
            var capRadius = MathF.Max(Roll(h, 4, AnomalyConfig.MushroomMinCapRadius, AnomalyConfig.MushroomMaxCapRadius),
                stemRadius * 2.4f);
            // The cap clears the highest ground under it by the stem's own height, so on a slope it still overhangs
            var rise = (int)MathF.Ceiling(MaxGroundUnder(x, z, capRadius)) - ground;
            if (rise > AnomalyConfig.MushroomMaxStemHeight) continue;
            var stemHeight = (int)Roll(h, 2, AnomalyConfig.MushroomMinStemHeight, AnomalyConfig.MushroomMaxStemHeight) + rise;
            var (sin, cos) = MathF.SinCos(SplitMix64.Unit(h, 5) * MathF.Tau);
            var lean = Roll(h, 6, 0f, 2f);
            var stem = new SweptForm(x, z, ground - 1, stemHeight, cos * lean, sin * lean, Curve: 1f,
                BaseRadius: stemRadius * 1.3f, TipRadius: stemRadius * 0.8f, Taper: 1f, Skirt: 0.5f, AxisX: cos, AxisZ: sin,
                BaseStretch: 1f, Stretch: 1.1f, Hash: h);
            var (tx, tz) = stem.SpineAt(1f);
            var cap = new FloatingRock(tx, stem.Top, tz, capRadius, DomeShare: 0.45f, KeelShare: 0.4f,
                SplitMix64.Mix(h));
            if (cap.Top > Ceiling || cap.Top - ground > BandRoom) continue;
            stems.Add(stem);
            caps.Add(cap);
        }
        return stems.Count == 0 ? null
            : new AnomalySite(AnomalyKind.MushroomRock, cx, cz, bare, stems: stems.ToArray(), rocks: caps.ToArray());
    }

    /// <summary>A domed grassy hill with a hall inside, on ground level enough to floor it, lit by an oculus and a door.</summary>
    internal static AnomalySite? HollowHill(float cx, float cz, ulong hash)
    {
        var radius = Roll(hash, 10, AnomalyConfig.HollowMinRadius, AnomalyConfig.HollowMaxRadius);
        var height = radius * Roll(hash, 11, AnomalyConfig.HollowMinHeightShare, AnomalyConfig.HollowMaxHeightShare);
        var low = MinGroundUnder(cx, cz, radius);
        var high = MaxGroundUnder(cx, cz, radius);
        if (high - low > AnomalyConfig.HollowMaxGroundSpread) return null;
        for (var k = 0; k < 8; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 8f);
            if (!Dry(cx + c * radius, cz + s * radius, coast: false)) return null;
        }
        var floor = (int)MathF.Floor(high) + 1;
        var inner = radius - AnomalyConfig.HollowShell;
        var dome = new HollowDome(MathF.Floor(cx) + 0.5f, floor, MathF.Floor(cz) + 0.5f, radius, height,
            AnomalyConfig.HollowShell, inner * AnomalyConfig.HollowSkylightShare, SplitMix64.Unit(hash, 12) * MathF.Tau,
            AnomalyConfig.HollowDoorHalfWidth, AnomalyConfig.HollowDoorHeight, floor - (int)MathF.Floor(low) + 2, hash);
        return dome.Top > Ceiling ? null
            : new AnomalySite(AnomalyKind.HollowHill, cx, cz, bare: false, dome: dome);
    }

    // The highest and lowest ground under a disc: its center and two rings of eight
    private static float MaxGroundUnder(float x, float z, float radius) => GroundUnder(x, z, radius, MathF.Max);

    private static float MinGroundUnder(float x, float z, float radius) => GroundUnder(x, z, radius, MathF.Min);

    private static float GroundUnder(float x, float z, float radius, Func<float, float, float> pick)
    {
        var value = Ground(x, z);
        for (var k = 0; k < 16; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 8f);
            var r = k < 8 ? radius * 0.5f : radius * 0.95f;
            value = pick(value, Ground(x + c * r, z + s * r));
        }
        return value;
    }
}
