using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.DesertRocks;

/// <summary>
/// Builds one desert rock formation of each kind round a site's center (<see cref="DesertRockSites"/>) from the shared
/// shapes: <see cref="LayeredRock"/> bodies (a butte's base and tower, a plinth, a cave rock), <see cref="ArchRib"/>s,
/// hoodoo <see cref="SweptForm"/>s, a <see cref="WaveSwell"/> field and the <see cref="RockBore"/> hollows eroded into
/// them. Each builder reads only the column functions (<see cref="TerrainGenerator.LandHeightAt"/>, the biome, water and
/// cut fields), never <see cref="Chunks.ColumnCache"/>, and returns null when the ground cannot hold the form (too
/// uneven, wet, cut, off the desert, or no room under the ceiling). A pure function of the center and the hash.
/// </summary>
internal static class DesertRockForms
{
    /// <summary>The farthest any cell of a site lies from its center.</summary>
    internal static readonly int Reach = (int)MathF.Ceiling(MathF.Max(MathF.Max(
        // A butte's satellite beyond its spread
        DesertRockConfig.ButteSatelliteSpread + 8f * 1.6f * 1.42f * 1.3f,
        DesertRockConfig.ButteMaxBaseRadius * 1.5f * 1.42f * 1.3f),
        MathF.Max(
            // A great arch's fin past its foot
            DesertRockConfig.GreatMaxHalfSpan + 7f + 7.5f * 2.2f * 1.42f * 1.3f * 1.6f,
            MathF.Max(DesertRockConfig.WaveMaxHalfLength * 1.35f + 14f,
                DesertRockConfig.CaveMaxRadius * 1.7f * 1.42f * 1.3f + 4f)))) + 2;

    private static int Ceiling => (int)WorldGenerationConfig.DynamicReliefCeilingHeight - DesertRockConfig.CeilingClearance;

    // A form's band starts at its column's ground, and the band holds 128 cells
    private const int BandRoom = 120;

    private static float Ground(float x, float z) => TerrainGenerator.LandHeightAt(x, z);

    /// <summary>Whether a form may stand on (x, z): dry, uncut desert land.</summary>
    private static bool Fits(float x, float z) =>
        TerrainGenerator.BiomeAt(x, z) == Biome.Desert
        && TerrainGenerator.SurfaceWaterWeight(x, z) <= 0f
        && TerrainGenerator.CutDepthAt(x, z) == 0;

    /// <summary>Whether (x, z) and eight points round it at <paramref name="radius"/> all fit.</summary>
    private static bool RingFits(float x, float z, float radius)
    {
        if (!Fits(x, z)) return false;
        for (var k = 0; k < 8; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 8f);
            if (!Fits(x + c * radius, z + s * radius)) return false;
        }
        return true;
    }

    private static float Roll(ulong hash, int index, float min, float max) =>
        MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));

    private static (float X, float Z) Direction(ulong hash, int index)
    {
        var (sin, cos) = MathF.SinCos(SplitMix64.Unit(hash, index) * MathF.Tau);
        return (cos, sin);
    }

    /// <summary>A butte: a base of stepped strata, a sheer tower with a rounded shoulder, maybe a summit block, smaller
    /// buttes or hoodoos beside it and an alcove eroded into the base.</summary>
    internal static DesertRockSite? Butte(float cx, float cz, ulong hash)
    {
        var size = SplitMix64.Unit(hash, 10);
        var baseRadius = MathUtils.Lerp(DesertRockConfig.ButteMinBaseRadius, DesertRockConfig.ButteMaxBaseRadius, size);
        var stretch = Roll(hash, 12, 1.05f, 1.5f);
        var reach = baseRadius * stretch;
        var (lo, hi) = GroundSpan(cx, cz, reach);
        if (hi - lo > DesertRockConfig.MaxGroundSpread || !RingFits(cx, cz, reach)) return null;
        var (ax, az) = Direction(hash, 11);
        var baseY = (int)MathF.Floor(lo);
        var baseHeight = (int)(Roll(hash, 13, DesertRockConfig.ButteMinBaseHeight, DesertRockConfig.ButteMaxBaseHeight) + (hi - lo));
        var bodies = new List<LayeredRock>
        {
            new(cx, cz, baseY, baseHeight, baseRadius, baseRadius * Roll(hash, 14, 0.72f, 0.86f), stretch, ax, az,
                Squareness: 2.6f, LayerBlocks: 2, CapBlocks: 0f, Jitter: 0.12f, SplitMix64.Mix(hash ^ 1)),
        };

        var towerRadius = baseRadius * Roll(hash, 15, DesertRockConfig.ButteMinTowerShare, DesertRockConfig.ButteMaxTowerShare);
        var towerBase = baseY + baseHeight - 1;
        var towerHeight = (int)(MathUtils.Lerp(DesertRockConfig.ButteMinTowerHeight, DesertRockConfig.ButteMaxTowerHeight,
            MathF.Pow(size, 0.8f)) * Roll(hash, 16, 0.75f, 1f));
        towerHeight = Math.Min(towerHeight, Math.Min(Ceiling, baseY + BandRoom) - towerBase);
        if (towerHeight < DesertRockConfig.ButteMinTowerHeight * 0.6f) return null;
        var (ox, oz) = Direction(hash, 18);
        var offset = Roll(hash, 17, 0f, baseRadius * 0.2f);
        var tx = cx + ox * offset;
        var tz = cz + oz * offset;
        var towerStretch = stretch * Roll(hash, 20, 0.9f, 1.15f);
        // Now and then a narrower summit block crowns the tower, a second step in its profile
        var summit = SplitMix64.Unit(hash, 23) < 0.4f && towerHeight > 22;
        var summitHeight = summit ? (int)Roll(hash, 24, 5f, 10f) : 0;
        bodies.Add(new LayeredRock(tx, tz, towerBase, towerHeight - summitHeight, towerRadius,
            towerRadius * Roll(hash, 19, 0.9f, 1f), towerStretch, ax, az, Squareness: 3.6f, LayerBlocks: 4,
            CapBlocks: summit ? 1f : Roll(hash, 21, 1.5f, 3.5f), Jitter: 0.045f, SplitMix64.Mix(hash ^ 2)));
        if (summit)
            bodies.Add(new LayeredRock(tx, tz, towerBase + towerHeight - summitHeight - 1, summitHeight + 1,
                towerRadius * 0.7f, towerRadius * 0.64f, towerStretch, ax, az, Squareness: 3.2f, LayerBlocks: 3,
                CapBlocks: Roll(hash, 25, 1.5f, 3f), Jitter: 0.06f, SplitMix64.Mix(hash ^ 3)));

        // Up to two smaller buttes or hoodoo spires stand apart beside it
        var spires = new List<SweptForm>();
        var satellites = (int)(SplitMix64.Unit(hash, 26) * 3f);
        for (var k = 0; k < satellites; k++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            var (dx, dz) = Direction(h, 0);
            var radius = Roll(h, 1, 3f, 6f);
            var distance = reach * 1.15f + radius + Roll(h, 2, 3f, DesertRockConfig.ButteSatelliteSpread - reach * 0.5f);
            var x = MathF.Floor(cx + dx * distance) + 0.5f;
            var z = MathF.Floor(cz + dz * distance) + 0.5f;
            var (slo, shi) = GroundSpan(x, z, radius);
            if (shi - slo > DesertRockConfig.MaxGroundSpread * 0.6f || !RingFits(x, z, radius)) continue;
            var floor = (int)MathF.Floor(slo);
            var height = (int)(Roll(h, 3, 10f, 26f) + (shi - slo));
            height = Math.Min(height, Ceiling - floor);
            if (height < 8) continue;
            if (SplitMix64.Unit(h, 4) < 0.5f)
            {
                bodies.Add(new LayeredRock(x, z, floor, height, radius, radius * Roll(h, 5, 0.82f, 0.98f), Roll(h, 6, 1f, 1.4f),
                    ax, az, Squareness: 3.4f, LayerBlocks: 3, CapBlocks: Roll(h, 7, 1.5f, 3f), Jitter: 0.07f,
                    SplitMix64.Mix(h ^ 4)));
                continue;
            }
            var (lx, lz) = Direction(h, 8);
            var lean = Roll(h, 9, 0f, 2.5f);
            spires.Add(new SweptForm(x, z, floor - 1, height, lx * lean, lz * lean, Curve: 1.3f,
                BaseRadius: radius * 0.6f, TipRadius: radius * 0.38f, Taper: 0.8f, Skirt: 0.6f, AxisX: lx, AxisZ: lz,
                BaseStretch: 1f, Stretch: 1.2f, Hash: SplitMix64.Mix(h ^ 5)));
        }

        // An alcove eroded into the base from one side, under the tower's foot
        var hollows = new List<RockBore>();
        if (SplitMix64.Unit(hash, 27) < DesertRockConfig.ButteAlcoveChance)
        {
            var (dx, dz) = Direction(hash, 28);
            var start = reach * 1.42f * 1.3f + 2f;
            var sx = cx - dx * start;
            var sz = cz - dz * start;
            var floorY = (int)MathF.Floor(Ground(cx - dx * reach, cz - dz * reach)) + 1;
            var headroom = baseY + baseHeight + towerHeight / 3 - DesertRockConfig.HollowMinRoof - floorY;
            var height = MathF.Min(Roll(hash, 29, 4f, 6f), headroom / (1f + RockBore.Flare));
            if (height >= DesertRockConfig.HollowMinHeadroom)
                hollows.Add(new RockBore(sx, sz, dx, dz, floorY, start - baseRadius * 0.35f, Roll(hash, 30, 2.5f, 3.8f),
                    height, Through: false, SplitMix64.Mix(hash ^ 6)));
        }

        var site = new DesertRockSite(DesertRockKind.Butte, cx, cz, bodies: bodies.ToArray(), spires: spires.ToArray(),
            hollows: hollows.ToArray());
        return Fits(site) ? site : null;
    }

    /// <summary>A slender arch: a thin rib on two slim legs, each on a low plinth.</summary>
    internal static DesertRockSite? SlenderArch(float cx, float cz, ulong hash) =>
        Arch(DesertRockKind.SlenderArch, cx, cz, hash,
            Roll(hash, 10, DesertRockConfig.SlenderMinHalfSpan, DesertRockConfig.SlenderMaxHalfSpan),
            Roll(hash, 11, DesertRockConfig.SlenderMinRise, DesertRockConfig.SlenderMaxRise),
            footRadius: Roll(hash, 12, 2.6f, 3.5f), crownRadius: Roll(hash, 13, 1.7f, 2.3f), depth: Roll(hash, 14, 1.8f, 2.5f));

    /// <summary>A massive arch: a thick rib on broad buttressed legs, now and then running on into a rock fin.</summary>
    internal static DesertRockSite? GreatArch(float cx, float cz, ulong hash) =>
        Arch(DesertRockKind.GreatArch, cx, cz, hash,
            Roll(hash, 10, DesertRockConfig.GreatMinHalfSpan, DesertRockConfig.GreatMaxHalfSpan),
            Roll(hash, 11, DesertRockConfig.GreatMinRise, DesertRockConfig.GreatMaxRise),
            footRadius: Roll(hash, 12, 4.5f, 6.5f), crownRadius: Roll(hash, 13, 3.6f, 5f), depth: Roll(hash, 14, 4f, 6f));

    private static DesertRockSite? Arch(DesertRockKind kind, float cx, float cz, ulong hash, float halfSpan, float rise,
        float footRadius, float crownRadius, float depth)
    {
        var great = kind == DesertRockKind.GreatArch;
        var bias = Roll(hash, 15, -0.18f, 0.18f);
        // The legs' inner faces stay apart: the opening at the ground is at least a few blocks wide
        halfSpan = MathF.Max(halfSpan, footRadius * (1f + MathF.Abs(bias)) * (1f + ArchRib.Roughness) + 2.5f);
        var (ax, az) = Direction(hash, 16);
        cx = MathF.Floor(cx) + 0.5f;
        cz = MathF.Floor(cz) + 0.5f;
        if (!RingFits(cx, cz, halfSpan + footRadius)) return null;
        var groundA = Ground(cx - ax * halfSpan, cz - az * halfSpan);
        var groundB = Ground(cx + ax * halfSpan, cz + az * halfSpan);
        var low = MathF.Min(groundA, groundB);
        var high = MathF.Max(groundA, groundB);
        if (high - low > DesertRockConfig.MaxGroundSpread * 0.7f) return null;
        var baseY = (int)MathF.Floor(low);
        rise += high - low;
        var rib = new ArchRib(cx, cz, ax, az, baseY, halfSpan, rise, footRadius, crownRadius,
            FootDepth: depth * Roll(hash, 17, 1.3f, 1.6f), Depth: depth, LegBias: bias, SplitMix64.Mix(hash ^ 1));
        if (rib.Top > Ceiling || rib.Top - baseY > BandRoom) return null;

        // A plinth under each foot, pushed a little outward so it buttresses the leg without closing the opening
        var bodies = new List<LayeredRock>();
        for (var side = 0; side < 2; side++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(side + 7) * 0x9E3779B97F4A7C15UL);
            var sign = side == 0 ? -1f : 1f;
            var radius = great ? Roll(h, 0, 4f, 6f) : footRadius * Roll(h, 0, 1f, 1.3f);
            var u = sign * (halfSpan + radius * (great ? 0.95f : 0.5f));
            var px = cx + ax * u;
            var pz = cz + az * u;
            var (plo, phi) = GroundSpan(px, pz, radius);
            var height = (great ? rise * Roll(h, 1, 0.2f, 0.4f) : Roll(h, 1, 1.5f, 4f)) + (phi - plo);
            bodies.Add(new LayeredRock(px, pz, (int)MathF.Floor(plo), (int)height, radius, radius * Roll(h, 2, 0.7f, 0.9f),
                Roll(h, 3, 1f, 1.3f), -az, ax, Squareness: great ? 2.8f : 2.4f, LayerBlocks: great ? 3 : 2,
                CapBlocks: Roll(h, 4, 1.5f, 3.5f), Jitter: 0.12f, SplitMix64.Mix(h ^ 2)));
        }
        // A great arch may run on past one foot into a long fin of rock, the cliff it was cut from
        if (great && SplitMix64.Unit(hash, 18) < 0.45f)
        {
            var h = SplitMix64.Mix(hash ^ 0x46494E);
            var sign = SplitMix64.Unit(h, 0) < 0.5f ? -1f : 1f;
            var radius = Roll(h, 1, 5f, 7.5f);
            var stretch = Roll(h, 2, 1.8f, 2.2f);
            var u = sign * (halfSpan + footRadius + radius * stretch * 0.8f);
            var fx = cx + ax * u;
            var fz = cz + az * u;
            var (flo, fhi) = GroundSpan(fx, fz, radius * stretch);
            if (fhi - flo <= DesertRockConfig.MaxGroundSpread && RingFits(fx, fz, radius * stretch))
                bodies.Add(new LayeredRock(fx, fz, (int)MathF.Floor(flo), (int)(rise * Roll(h, 3, 0.5f, 0.85f) + fhi - flo),
                    radius, radius * 0.8f, stretch, ax, az, Squareness: 3f, LayerBlocks: 3, CapBlocks: Roll(h, 4, 2f, 4f),
                    Jitter: 0.08f, SplitMix64.Mix(h ^ 3)));
        }

        var site = new DesertRockSite(kind, cx, cz, bodies: bodies.ToArray(), ribs: [rib]);
        return Fits(site) && OpeningClear(site, rib) ? site : null;
    }

    /// <summary>Whether the arch's opening is clear: over the middle of the span, from the ground up to under the crown,
    /// at least <see cref="DesertRockConfig.ArchMinOpening"/> cells of air.</summary>
    internal static bool OpeningClear(DesertRockSite site, ArchRib rib)
    {
        var x = (int)MathF.Floor(rib.CenterX);
        var z = (int)MathF.Floor(rib.CenterZ);
        var floor = (int)MathF.Floor(Ground(rib.CenterX, rib.CenterZ)) + 1;
        var under = (int)MathF.Floor(rib.CrownUnderside);
        if (under - floor < DesertRockConfig.ArchMinOpening) return false;
        for (var y = floor; y < under; y++)
            if (site.Contains(x, y, z)) return false;
        return true;
    }

    /// <summary>A wave rock: rounded slickrock swells cut by a winding trough.</summary>
    internal static DesertRockSite? WaveRock(float cx, float cz, ulong hash)
    {
        var halfLength = Roll(hash, 10, DesertRockConfig.WaveMinHalfLength, DesertRockConfig.WaveMaxHalfLength);
        var halfWidth = halfLength * Roll(hash, 11, 0.45f, 0.7f);
        var (lo, hi) = GroundSpan(cx, cz, halfLength);
        if (hi - lo > DesertRockConfig.MaxGroundSpread || !RingFits(cx, cz, halfLength)) return null;
        var (ax, az) = Direction(hash, 12);
        var baseY = (int)MathF.Floor(lo);
        var count = 3 + (int)(SplitMix64.Unit(hash, 13) * 3f);
        var domes = new WaveSwell.Dome[count];
        for (var k = 0; k < count; k++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            var t = count == 1 ? 0f : k / (count - 1f) * 2f - 1f;
            var u = t * halfLength * 0.7f + Roll(h, 0, -3f, 3f);
            var v = Roll(h, 1, -0.35f, 0.35f) * halfWidth;
            var turn = Roll(h, 2, -0.7f, 0.7f);
            var (s, c) = MathF.SinCos(turn);
            var dax = ax * c - az * s;
            var daz = az * c + ax * s;
            var height = Roll(h, 3, DesertRockConfig.WaveMinHeight, DesertRockConfig.WaveMaxHeight) + (hi - lo);
            domes[k] = new WaveSwell.Dome(cx + ax * u - az * v, cz + az * u + ax * v, dax, daz,
                Roll(h, 4, 8f, 14f), Roll(h, 5, 6f, 11f), height);
        }
        var swell = new WaveSwell(baseY, domes, cx, cz, ax, az,
            troughDepth: Roll(hash, 14, 4f, 8f), troughWidth: Roll(hash, 15, 2.5f, 4.5f), troughWave: Roll(hash, 16, 2f, 5f),
            troughPeriod: halfLength * Roll(hash, 17, 0.18f, 0.3f), troughPhase: SplitMix64.Unit(hash, 18) * MathF.Tau);
        if (swell.Top > Ceiling || swell.Top - baseY > BandRoom) return null;
        var site = new DesertRockSite(DesertRockKind.WaveRock, cx, cz, swell: swell);
        return Fits(site) ? site : null;
    }

    /// <summary>A cave rock: a domed, layered rock with a walk-through tunnel and alcoves, or one deep grotto.</summary>
    internal static DesertRockSite? CaveRock(float cx, float cz, ulong hash)
    {
        var radius = Roll(hash, 10, DesertRockConfig.CaveMinRadius, DesertRockConfig.CaveMaxRadius);
        var stretch = Roll(hash, 11, 1.25f, 1.7f);
        var (lo, hi) = GroundSpan(cx, cz, radius * stretch);
        if (hi - lo > DesertRockConfig.MaxGroundSpread || !RingFits(cx, cz, radius * stretch)) return null;
        var (ax, az) = Direction(hash, 12);
        var baseY = (int)MathF.Floor(lo);
        var height = (int)(Roll(hash, 13, DesertRockConfig.CaveMinHeight, DesertRockConfig.CaveMaxHeight) + (hi - lo));
        height = Math.Min(height, Ceiling - baseY);
        var cap = height * Roll(hash, 14, 0.3f, 0.5f);
        var body = new LayeredRock(cx, cz, baseY, height, radius, radius * Roll(hash, 15, 0.7f, 0.85f), stretch, ax, az,
            Squareness: 2.3f, LayerBlocks: SplitMix64.Unit(hash, 16) < 0.5f ? 2 : 3, CapBlocks: cap, Jitter: 0.1f,
            SplitMix64.Mix(hash ^ 1));
        // The roof over a hollow stays at least HollowMinRoof thick under the shoulder
        var roofLine = baseY + height - cap * 0.5f - DesertRockConfig.HollowMinRoof;

        var hollows = new List<RockBore>();
        if (SplitMix64.Unit(hash, 17) < 0.55f)
        {
            // A tunnel straight through the short way, flared at both mouths, and an alcove or two from the long ends
            var (dx, dz) = (-az, ax);
            var reach = radius * 1.42f * 1.3f + 2f;
            var floorY = (int)MathF.Floor(MathF.Max(Ground(cx - dx * reach * 0.6f, cz - dz * reach * 0.6f),
                Ground(cx + dx * reach * 0.6f, cz + dz * reach * 0.6f))) + 1;
            var tunnel = Bore(hash, 18, cx - dx * reach, cz - dz * reach, dx, dz, floorY, 2f * reach,
                Roll(hash, 19, 2.4f, 3.5f), Roll(hash, 20, 4f, 6.5f), roofLine, through: true);
            if (tunnel is null) return null;
            hollows.Add(tunnel.Value);
            var alcoves = 1 + (SplitMix64.Unit(hash, 21) < 0.4f ? 1 : 0);
            for (var k = 0; k < alcoves; k++)
            {
                var sign = k == 0 ? -1f : 1f;
                var along = radius * stretch * 1.42f * 1.3f + 2f;
                var mx = cx + ax * sign * along;
                var mz = cz + az * sign * along;
                var alcove = Bore(SplitMix64.Mix(hash ^ (ulong)(k + 9)), 0, mx, mz, -ax * sign, -az * sign,
                    (int)MathF.Floor(Ground(cx + ax * sign * radius * stretch, cz + az * sign * radius * stretch)) + 1,
                    along - radius * stretch * 0.45f, Roll(hash, 22 + k, 2f, 3f), Roll(hash, 24 + k, 3.5f, 5f), roofLine,
                    through: false);
                if (alcove is { } a) hollows.Add(a);
            }
        }
        else
        {
            // One grotto from a long end deep into the rock, wide and tall enough to stand in and look out of
            var sign = SplitMix64.Unit(hash, 18) < 0.5f ? -1f : 1f;
            var along = radius * stretch * 1.42f * 1.3f + 2f;
            var mx = cx + ax * sign * along;
            var mz = cz + az * sign * along;
            var grotto = Bore(hash, 19, mx, mz, -ax * sign, -az * sign,
                (int)MathF.Floor(Ground(cx + ax * sign * radius * stretch, cz + az * sign * radius * stretch)) + 1,
                along + radius * stretch * 0.1f, MathF.Min(Roll(hash, 20, 3.5f, 5.5f), radius * 0.45f),
                Roll(hash, 21, 5.5f, 8.5f), roofLine, through: false);
            if (grotto is null) return null;
            hollows.Add(grotto.Value);
        }

        var site = new DesertRockSite(DesertRockKind.CaveRock, cx, cz, bodies: [body], hollows: hollows.ToArray());
        return Fits(site) ? site : null;
    }

    // A bore whose roof stays under the roof line, its height cut to fit, or null when it no longer leaves headroom
    private static RockBore? Bore(ulong hash, int index, float x, float z, float dx, float dz, int floorY, float length,
        float halfWidth, float height, float roofLine, bool through)
    {
        height = MathF.Min(height, (roofLine - floorY) / ((1f + RockBore.Flare) * 1.2f));
        if (height < DesertRockConfig.HollowMinHeadroom) return null;
        return new RockBore(x, z, dx, dz, floorY, length, halfWidth, height, through,
            SplitMix64.Mix(hash + (ulong)index * 0x9E3779B97F4A7C15UL));
    }

    // Every formation fits under the ceiling and inside its band's room over its lowest ground
    private static bool Fits(DesertRockSite site) =>
        site.Top <= Ceiling && site.Top - (int)MathF.Floor(Ground(site.CenterX, site.CenterZ)) <= BandRoom;

    /// <summary>The lowest and highest ground under a disc of <paramref name="radius"/>.</summary>
    private static (float Low, float High) GroundSpan(float x, float z, float radius)
    {
        var low = Ground(x, z);
        var high = low;
        for (var k = 0; k < 16; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 8f);
            var r = k < 8 ? radius * 0.5f : radius;
            var g = Ground(x + c * r, z + s * r);
            low = MathF.Min(low, g);
            high = MathF.Max(high, g);
        }
        return (low, high);
    }
}
