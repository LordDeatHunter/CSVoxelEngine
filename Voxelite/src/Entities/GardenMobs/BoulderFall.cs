using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The heavy blow both garden bosses can shake the hall with: a wave runs out over the floor from where it struck (jump
/// it), and boulders come loose from the ceiling over marked discs, one after the other. The first discs lie under the
/// fighters, wherever in the hall they stand, the rest anywhere on open floor, no two on top of each other and none in a
/// pillar or a wall. The discs never move once shown. <see cref="Shed"/> drops boulders alone, a few at a time. GL-free.
/// </summary>
internal static class BoulderFall
{
    // Tries at a free spot for each spare boulder
    private const int Tries = 24;

    /// <summary>Lays the wave from <paramref name="from"/>, which starts running after <paramref name="lead"/> seconds, and
    /// <paramref name="boulders"/> discs, the first striking <see cref="GardenBossConfig.BoulderFirstSeconds"/> after it.</summary>
    public static void Lay(GardenBoss body, in GardenArena arena, IReadOnlyList<IMobTarget> fighters, Vector3 from, float lead,
        int boulders, Random random)
    {
        body.Lay(GardenMark.Wave(from, GardenBossConfig.ShockwaveReach, lead));
        var spots = Spots(arena, fighters, Math.Min(boulders, GardenBossConfig.BoulderMax), random);
        for (var i = 0; i < spots.Count; i++)
            body.Lay(GardenMark.Boulder(arena.OnFloor(spots[i]), arena.Height,
                lead + GardenBossConfig.BoulderFirstSeconds + i * GardenBossConfig.BoulderGapSeconds));
    }

    /// <summary>
    /// Lays wave <paramref name="wave"/> (from 0) of the rocks a shaken ceiling sheds: up to half of them under fighters,
    /// taking turns over the waves, the rest anywhere, all apart from each other and from the ones still falling, so there
    /// is always floor to step onto.
    /// </summary>
    public static void Shed(GardenBoss body, in GardenArena arena, IReadOnlyList<IMobTarget> fighters, int wave, Random random)
    {
        var falling = new List<Vector2>();
        foreach (var mark in body.Marks)
            if (mark.Kind == GardenMarkKind.Boulder) falling.Add(new Vector2(mark.Origin.X, mark.Origin.Z));
        const int most = GardenBossConfig.RocksPerWave / 2;
        var under = new List<IMobTarget>(most);
        for (var i = 0; i < Math.Min(most, fighters.Count); i++) under.Add(fighters[(wave * most + i) % fighters.Count]);

        var count = Math.Min(GardenBossConfig.RocksPerWave, GardenBossConfig.BoulderMax - falling.Count);
        foreach (var spot in Spots(arena, under, count, random, falling))
            body.Lay(GardenMark.Boulder(arena.OnFloor(spot), arena.Height, GardenBossConfig.RockLeadSeconds));
    }

    /// <summary>Where <paramref name="count"/> boulders come down: under each fighter first, then on random open floor,
    /// apart from each other and from every spot <paramref name="taken"/> already. Fewer when the hall has no room for them
    /// all.</summary>
    internal static List<Vector2> Spots(in GardenArena arena, IReadOnlyList<IMobTarget> fighters, int count, Random random,
        IReadOnlyList<Vector2>? taken = null)
    {
        const float clearance = GardenBossConfig.BoulderRadius * 0.6f;
        taken ??= [];
        var spots = new List<Vector2>(Math.Max(0, count));
        for (var i = 0; i < fighters.Count && spots.Count < count; i++)
        {
            var under = arena.Clamp(new Vector2(fighters[i].Eye.X, fighters[i].Eye.Z), clearance);
            if (arena.IsOpen(under, clearance * 0.99f) && IsApart(spots, under) && IsApart(taken, under)) spots.Add(under);
        }
        for (var tries = count * Tries; tries > 0 && spots.Count < count; tries--)
        {
            var spot = arena.Center + new Vector2((random.NextSingle() * 2f - 1f) * (arena.HalfX - clearance),
                (random.NextSingle() * 2f - 1f) * (arena.HalfZ - clearance));
            if (arena.IsOpen(spot, clearance) && IsApart(spots, spot) && IsApart(taken, spot)) spots.Add(spot);
        }
        return spots;
    }

    private static bool IsApart(IReadOnlyList<Vector2> spots, Vector2 spot)
    {
        for (var i = 0; i < spots.Count; i++)
            if (Vector2.Distance(spots[i], spot) < GardenBossConfig.BoulderSpacing) return false;
        return true;
    }
}
