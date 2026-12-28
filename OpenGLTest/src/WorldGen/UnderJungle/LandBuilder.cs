using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// Works out the columns of one square of the underground jungle: gathers the halls, ways, pillars and roof teeth that
/// can reach it, then gives each column on its own (<see cref="Column"/>), before the look at its neighbors that
/// <see cref="LandChunk"/> takes for banks and falls. Every answer is a pure function of the column and the seed, so
/// two squares that share one agree on it. Not thread-safe; built, used and dropped by one thread.
/// </summary>
internal sealed class LandBuilder
{
    private const ulong ToothSalt = 0x6B11UL;
    private const ulong PillarSalt = 0x6B12UL;

    private readonly record struct Spike(float X, float Z, float Radius);

    private readonly List<JungleHall> _halls = [];
    private readonly List<JungleWay> _ways = [];
    private readonly List<Spike> _teeth = [];
    private readonly List<Spike> _pillars = [];

    /// <summary>Whether any of the land can lie in the square.</summary>
    internal bool Any { get; }

    internal LandBuilder(int x0, int z0, int size)
    {
        Any = JungleHalls.Collect(x0, z0, size, _halls, _ways);
        if (!Any) return;
        Any = Reaches(x0, z0, size);
        if (!Any) return;
        Gather(_teeth, x0, z0, size, UnderJungleConfig.ToothCell, UnderJungleConfig.MaxToothRadius, ToothSalt,
            UnderJungleConfig.ToothChance, UnderJungleConfig.MinToothRadius, UnderJungleConfig.MaxToothRadius);
        Gather(_pillars, x0, z0, size, UnderJungleConfig.PillarCell,
            UnderJungleConfig.MaxPillarRadius + UnderJungleConfig.PillarFlareRun, PillarSalt,
            UnderJungleConfig.PillarChance, UnderJungleConfig.MinPillarRadius, UnderJungleConfig.MaxPillarRadius);
        _pillars.RemoveAll(p => HallEdge(p.X, p.Z) < UnderJungleConfig.PillarInside + p.Radius || OnTrail(p));
    }

    // Whether the square's middle lies near enough to any opening for one of its columns to matter
    private bool Reaches(int x0, int z0, int size)
    {
        var half = size * 0.5f;
        var reach = half * 1.42f + UnderJungleConfig.WarpReach * 1.42f + UnderJungleConfig.FineWarpReach * 1.42f
                    + UnderJungleConfig.GlowReach + 1f;
        return OutlineAt(x0 + half, z0 + half, out _) > -reach;
    }

    // Whether a pillar would stand on the trail along a way's middle, which runs from one hall's center to the next
    private bool OnTrail(Spike pillar)
    {
        UnderJungleField.Warp(pillar.X, pillar.Z, out var wx, out var wz, out _);
        foreach (var way in _ways)
        {
            WayEdge(way, wx, wz, out _, out var off);
            if (off < pillar.Radius + UnderJungleConfig.TrailTo) return true;
        }
        return false;
    }

    private static void Gather(List<Spike> into, int x0, int z0, int size, int cell, float reach, ulong salt, float chance,
        float minRadius, float maxRadius)
    {
        int cx0 = MathUtils.FloorToInt((x0 - reach) / cell), cx1 = MathUtils.FloorToInt((x0 + size + reach) / cell);
        int cz0 = MathUtils.FloorToInt((z0 - reach) / cell), cz1 = MathUtils.FloorToInt((z0 + size + reach) / cell);
        for (var cx = cx0; cx <= cx1; cx++)
        for (var cz = cz0; cz <= cz1; cz++)
        {
            var hash = SplitMix64.Mix(SplitMix64.Hash(cx, cz, WorldGenerationConfig.Seed) ^ salt);
            if (SplitMix64.Unit(hash, 0) >= chance) continue;
            into.Add(new Spike((cx + SplitMix64.Unit(hash, 1)) * cell, (cz + SplitMix64.Unit(hash, 2)) * cell,
                MathUtils.Lerp(minRadius, maxRadius, SplitMix64.Unit(hash, 3))));
        }
    }

    // How far inside the unwarped outline a point lies, over halls, ways and pockets; hallEdge over the halls alone
    private float OutlineAt(float x, float z, out float hallEdge)
    {
        hallEdge = float.MinValue;
        var edge = float.MinValue;
        foreach (var hall in _halls)
        {
            hallEdge = MathF.Max(hallEdge, hall.Radius - Distance(x - hall.X, z - hall.Z));
            foreach (var pocket in hall.Pockets)
                edge = MathF.Max(edge, pocket.Radius - Distance(x - pocket.X, z - pocket.Z));
        }
        foreach (var way in _ways)
            edge = MathF.Max(edge, WayEdge(way, x, z, out _, out _));
        return MathF.Max(edge, hallEdge);
    }

    // How far inside the halls alone a column lies, warped as Column warps it
    private float HallEdge(float x, float z)
    {
        UnderJungleField.Warp(x, z, out var wx, out var wz, out _);
        OutlineAt(wx, wz, out var hallEdge);
        return hallEdge;
    }

    private static float WayEdge(in JungleWay way, float x, float z, out float halfWidth, out float off)
    {
        float dx = way.X1 - way.X0, dz = way.Z1 - way.Z0;
        var t = MathUtils.Clamp01(((x - way.X0) * dx + (z - way.Z0) * dz) / (dx * dx + dz * dz));
        var out01 = 2f * t - 1f;
        halfWidth = way.HalfWidth * (1f + UnderJungleConfig.WayFlare * out01 * out01);
        off = Distance(x - (way.X0 + dx * t), z - (way.Z0 + dz * t));
        return halfWidth - off;
    }

    private static float Distance(float dx, float dz) => MathF.Sqrt(dx * dx + dz * dz);

    // The roof's height edge blocks inside an outline: a quarter round up from the wall
    private static float Dome(float edge, float run, float height)
    {
        if (edge <= 0f) return 0f;
        var t = 1f - MathF.Min(1f, edge / run);
        return height * MathF.Sqrt(1f - t * t);
    }

    /// <summary>The column (<paramref name="x"/>, <paramref name="z"/>) by itself: without the banks its neighbors' water
    /// raises in it, the water that falls into it and the springs in its roof.</summary>
    internal LandColumn Column(int x, int z)
    {
        UnderJungleField.Warp(x, z, out var wx, out var wz, out var fine);

        // The opening's height and the outline, over everything that reaches here
        float open = 0f, lit = 0f, edge = -128f, hallEdge = -128f, trail = 0f;
        void Take(float inside, float run, float height)
        {
            edge = MathF.Max(edge, inside);
            open = Union(open, Dome(inside, run, height));
            lit = MathF.Max(lit, Dome(inside + UnderJungleConfig.GlowReach, run + UnderJungleConfig.GlowReach, height));
        }

        foreach (var hall in _halls)
        {
            var inside = hall.Radius - Distance(wx - hall.X, wz - hall.Z);
            hallEdge = MathF.Max(hallEdge, inside);
            if (inside > -UnderJungleConfig.GlowReach) Take(inside, UnderJungleConfig.WallRun, hall.Height);
            foreach (var pocket in hall.Pockets)
            {
                var into = pocket.Radius - Distance(wx - pocket.X, wz - pocket.Z);
                if (into > -UnderJungleConfig.GlowReach) Take(into, pocket.Radius * 0.6f, pocket.Height);
            }
        }
        foreach (var way in _ways)
        {
            var inside = WayEdge(way, wx, wz, out var halfWidth, out var off);
            trail = MathF.Max(trail, 1f - MathUtils.SmoothStep(UnderJungleConfig.TrailFrom, UnderJungleConfig.TrailTo, off));
            if (inside > -UnderJungleConfig.GlowReach) Take(inside, halfWidth * UnderJungleConfig.WayWallShare, way.Height);
        }
        if (edge <= -UnderJungleConfig.GlowReach) return LandColumn.Far;

        var level = UnderJungleField.Level(x, z);
        var glow = (byte)(255f * MathUtils.SmoothStep(UnderJungleConfig.GlowFromHeight, UnderJungleConfig.GlowToHeight, lit));
        var bright = (byte)(255f * UnderJungleField.Bright(x, z));
        var rock = LandColumn.Far with
        {
            Level = (short)MathF.Round(level), Edge = (sbyte)Math.Clamp(edge, -128f, 127f), Glow = glow, Bright = bright,
        };
        if (edge <= 0f || open < UnderJungleConfig.MinOpening) return rock;

        // Water, cliffs and mounds are the halls' own: a way keeps a plain, gentle floor all along, and so does the trail
        // from it to the hall's center wherever the ground climbs, so every hall can be walked to
        var inHall = MathUtils.SmoothStep(0f, 12f, hallEdge) * (UnderJungleField.OnClimb(level) ? 1f - trail : 1f);
        var river = MathF.Abs(UnderJungleField.River(x, z)) / (UnderJungleConfig.RiverWidth * MathF.Max(0.001f, inHall));
        var pool = UnderJungleField.Pool(x, z) - UnderJungleConfig.PoolFrom - (1f - inHall);
        var byWater = MathF.Max(1f - MathUtils.SmoothStep(1f, 2.4f, river), MathUtils.SmoothStep(-0.16f, -0.02f, pool)) * inHall;
        var ground = UnderJungleField.Terrace(x, z, level, inHall, byWater, out var waterLevel);

        var roof = level + open * (1f + UnderJungleConfig.RoofRoughness * UnderJungleField.Roof(x, z));
        foreach (var tooth in _teeth)
        {
            var into = tooth.Radius - Distance(x - tooth.X, z - tooth.Z);
            if (into > 0f && open > 16f) roof -= MathF.Min(into * UnderJungleConfig.ToothSlope, open * 0.4f);
        }
        roof = MathF.Min(roof, UnderJungleConfig.RoofLimitY);

        // A pillar closes the columns inside it and flares into the floor and the roof round it
        var pillar = float.MaxValue;
        foreach (var p in _pillars)
            pillar = MathF.Min(pillar, Distance(x - p.X, z - p.Z) - p.Radius + fine * 1.6f);
        if (pillar <= 0f) return rock;
        var flare = 1f - MathF.Min(1f, pillar / UnderJungleConfig.PillarFlareRun);
        flare = flare * flare * UnderJungleConfig.PillarFlareHeight;
        roof -= flare;

        var thicket = MathF.Max(MathF.Max(byWater, UnderJungleField.Thicket(x, z)), MathUtils.Clamp01(flare * 0.5f));
        var wet = MathF.Max(1f - river, pool > 0f ? 0.01f + pool : 0f);
        if (wet > 0f && pillar > 2f && hallEdge > UnderJungleConfig.WaterInside && roof >= waterLevel + UnderJungleConfig.TerraceStep + 1)
        {
            var depth = 1 + (int)MathF.Max(MathF.Max(0f, 1f - river) * UnderJungleConfig.RiverDepth, pool * UnderJungleConfig.PoolDepth);
            return rock with
            {
                Floor = (short)(waterLevel - Math.Min(depth, UnderJungleConfig.MaxWaterDepth)),
                Roof = (short)MathF.Floor(roof),
                WaterTop = (short)(waterLevel - 1),
                Thicket = 255,
            };
        }

        ground += UnderJungleField.Relief(x, z, fine) * inHall * (1f - byWater);
        var scree = 1f - MathF.Min(1f, edge / UnderJungleConfig.ScreeRun);
        ground += scree * scree * UnderJungleConfig.ScreeHeight * (0.6f + 0.4f * fine) + flare * 0.6f;
        var column = rock with
        {
            Floor = (short)MathF.Round(ground), Roof = (short)MathF.Floor(roof), Thicket = (byte)(255f * MathUtils.Clamp01(thicket)),
            OnTrail = trail > 0f,
            Burrowed = byWater <= 0f && trail <= 0f && UnderJungleField.IsBurrowed(x, z),
        };
        return column.Roof - column.Floor + 1 >= UnderJungleConfig.MinOpening ? column : rock;
    }

    // The higher of two openings, rounded where they meet
    private static float Union(float a, float b)
    {
        if (a <= 0f || b <= 0f) return MathF.Max(a, b);
        const float round = 6f;
        var near = MathF.Max(0f, round - MathF.Abs(a - b));
        return MathF.Max(a, b) + near * near / (4f * round);
    }
}
