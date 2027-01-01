using System;
using System.Numerics;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// One accepted row of dry towers (<see cref="DryTowerSites"/>) with the scree slope it stands on: the slope is highest at
/// the feet, sinks along the row toward its low end and runs out in a long hollow curve, farthest in front, with a cone of
/// debris out of every cleft and boulders on its lower half. The slope and the boulders are a rise over whatever the land
/// does, so the edge meets it without a step, and it banks down to nothing before any other landform; the towers stand at heights of their own. Immutable and pure of the seed.
/// </summary>
internal sealed class DryTowerGroup
{
    private const int SwellSalt = 0x44544731; // "DTG1"
    private const int RoughSalt = 0x44544732; // "DTG2"
    private const int PatchSalt = 0x44544733; // "DTG3"
    // How softly the slopes of two towers blend
    private const float BlendBlocks = 14f;

    internal readonly DryTower[] Towers;
    internal readonly DryTowerRock Rock;
    internal readonly float CenterX, CenterZ;
    internal readonly int MinX, MinZ, MaxX, MaxZ;

    private readonly DryTowerSlope _slope;
    private readonly DryTowerGround? _ground;
    private readonly ulong _hash;

    /// <summary>The same group on ground it shares with other landforms.</summary>
    internal DryTowerGroup On(DryTowerGround ground) => new(CenterX, CenterZ, Towers, _slope, Rock, _hash, ground);

    internal DryTowerGroup(float centerX, float centerZ, DryTower[] towers, DryTowerSlope slope, DryTowerRock rock, ulong hash,
        DryTowerGround? ground = null)
    {
        _ground = ground;
        (CenterX, CenterZ, Towers, Rock, _slope, _hash) = (centerX, centerZ, towers, rock, slope, hash);
        MinX = MinZ = int.MaxValue;
        MaxX = MaxZ = int.MinValue;
        var run = (int)MathF.Ceiling(slope.Longest * DryTowerConfig.BoulderEnd + DryTowerConfig.MaxBoulder);
        foreach (var tower in towers)
        {
            MinX = Math.Min(MinX, tower.Box.MinX - run);
            MinZ = Math.Min(MinZ, tower.Box.MinZ - run);
            MaxX = Math.Max(MaxX, tower.Box.MaxX + run);
            MaxZ = Math.Max(MaxZ, tower.Box.MaxZ + run);
        }
    }

    /// <summary>Whether the group's box meets the inclusive world box.</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        MaxX >= minX && MinX <= maxX && MaxZ >= minZ && MinZ <= maxZ;

    /// <summary>How far down the slope column (x, z) lies: 0 at a tower's foot, 1 where the slope ends, more past it.
    /// <paramref name="distance"/> is the same in blocks.</summary>
    internal float DownSlope(float x, float z, out float distance)
    {
        distance = float.MaxValue;
        foreach (var tower in Towers)
        {
            var d = tower.Distance(x, z);
            // A smooth minimum, never under the true distance's own zero
            var h = MathF.Max(0f, BlendBlocks - MathF.Abs(distance - d)) / BlendBlocks;
            distance = distance == float.MaxValue ? d : MathF.Min(distance, d) - h * h * BlendBlocks * 0.25f;
        }
        distance = MathF.Max(0f, distance);
        return distance / _slope.LengthToward(x - CenterX, z - CenterZ);
    }

    /// <summary>The scree's rise over the land at (x, z), <paramref name="down"/> the slope; 0 past its end.</summary>
    internal float ScreeRise(float x, float z, float down, float distance)
    {
        if (down >= 1f) return 0f;
        var fade = 1f - down;
        var rise = _slope.RiseAt(x - CenterX, z - CenterZ, down, distance);
        var open = MathF.Min(1f, distance / 12f) * fade;
        rise += (ValueLattice.Sample(x, 0f, z, DryTowerConfig.SwellSpacing, SwellSalt) - 0.5f) * 2f * DryTowerConfig.SwellHeight * open
                + (ValueLattice.Sample(x, 0f, z, DryTowerConfig.RoughSpacing, RoughSalt) - 0.5f) * 2f * DryTowerConfig.RoughHeight * open;
        return Math.Clamp(rise, 0f, Room(x, z) * DryTowerConfig.BankSlope);
    }

    /// <summary>How many blocks (x, z) lies from the nearest other landform on the slope: 0 on its ground, where nothing of
    /// the group may lie.</summary>
    internal float Room(float x, float z) => _ground?.Room(x, z) ?? DryTowerGround.FullRoom;

    /// <summary>How much fallen rock lies on the slope at (x, z), 0..1 (<see cref="DryTowerSlope.DebrisAt"/>).</summary>
    internal float Debris(float x, float z)
    {
        var down = DownSlope(x, z, out var distance);
        return _slope.DebrisAt(x - CenterX, z - CenterZ, down, distance);
    }

    /// <summary>Whether loose rock covers the ground at (x, z), <paramref name="down"/> the slope: all of it high up, patches
    /// near the end, between them the land's own ground.</summary>
    internal static bool IsScree(float x, float z, float down)
    {
        if (down <= DryTowerConfig.WholeScree) return true;
        if (down >= DryTowerConfig.ScreeEnd) return false;
        var share = 1f - MathUtils.SmoothStep(DryTowerConfig.WholeScree, DryTowerConfig.ScreeEnd, down);
        return ValueLattice.Sample(x, 0f, z, DryTowerConfig.ScreePatch, PatchSalt) < 0.14f + 0.8f * share;
    }

    /// <summary>How high a boulder stands over its ground at column (x, z), <paramref name="down"/> the slope; 0 off
    /// every one.</summary>
    internal float BoulderRise(int x, int z, float down)
    {
        if (down is <= 0f or > DryTowerConfig.BoulderEnd + 0.1f) return 0f;
        const int cell = DryTowerConfig.BoulderCell;
        var gx = (int)MathF.Floor(x / (float)cell);
        var gz = (int)MathF.Floor(z / (float)cell);
        var best = 0f;
        for (var i = gx - 1; i <= gx + 1; i++)
        for (var j = gz - 1; j <= gz + 1; j++)
        {
            var hash = SplitMix64.Mix(_hash ^ SplitMix64.Hash(i, j, WorldGenerationConfig.Seed));
            var cx = (i + SplitMix64.Unit(hash, 1)) * cell;
            var cz = (j + SplitMix64.Unit(hash, 2)) * cell;
            var size = SplitMix64.Unit(hash, 3);
            var radius = MathUtils.Lerp(DryTowerConfig.MinBoulder, DryTowerConfig.MaxBoulder, size * size * size);
            var (dx, dz) = (x + 0.5f - cx, z + 0.5f - cz);
            if (dx * dx + dz * dz > radius * radius * 2f || SplitMix64.Unit(hash, 0) >= BoulderChance(cx, cz)) continue;
            var (sin, cos) = MathF.SinCos(SplitMix64.Unit(hash, 4) * MathF.PI);
            var a = (dx * cos + dz * sin) / radius;
            var b = (dz * cos - dx * sin) / (radius * MathUtils.Lerp(0.6f, 0.95f, SplitMix64.Unit(hash, 5)));
            var off = MathF.Max(MathF.Max(MathF.Abs(a), MathF.Abs(b)), (MathF.Abs(a) + MathF.Abs(b)) * 0.72f);
            if (off >= 1f) continue;
            var tilt = a * MathUtils.Lerp(-0.5f, 0.5f, SplitMix64.Unit(hash, 6));
            best = MathF.Max(best, radius * (1.25f - 0.45f * off * off + tilt));
        }
        return best;
    }

    // Rare at the feet, most on the lower half, thinning out past the end
    private float BoulderChance(float x, float z)
    {
        var down = DownSlope(x, z, out var distance);
        if (distance < DryTowerConfig.MaxBoulder || Room(x, z) < DryTowerConfig.MaxBoulder * 2f) return 0f;
        return DryTowerConfig.BoulderChance * MathUtils.SmoothStep(0f, 0.55f, down)
               * (1f - MathUtils.SmoothStep(0.8f, DryTowerConfig.BoulderEnd, down));
    }

    /// <summary>The highest tower cell of column (x, z), or <see cref="int.MinValue"/>.</summary>
    internal int TowerTop(int x, int z, out bool cracked)
    {
        cracked = false;
        var best = int.MinValue;
        foreach (var tower in Towers)
        {
            var top = tower.TopAt(x, z, out var crack);
            if (top <= best) continue;
            best = top;
            cracked = crack;
        }
        return best;
    }

    /// <summary>How far round the row (x, z) lies, in blocks: what the scree's streaks are told apart by.</summary>
    internal float AcrossSlope(float x, float z) => MathF.Atan2(z - CenterZ, x - CenterX) * 60f;
}
