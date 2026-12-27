using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// Carves the room of a hollow island out of its finished land (<see cref="SkyIslandFeature.Hollow"/>): a few round lobes
/// under a domed ceiling, set close to a flank that a wide short mouth breaks through, sometimes a second hole through the
/// belly, often one in the roof that lets a shaft of light down, and a pool in the floor. The room is two heightfields, a
/// floor and a ceiling, so a column of the island only ever splits into the rock under it and the rock over it. An island
/// without a flank thick enough, or with a ruin on it, refuses. Pure.
/// </summary>
internal sealed class HollowCarver
{
    private const int Directions = 24;

    // A column the room cuts, in rows: the floor's highest cell, the ceiling's lowest, the pool's surface
    private struct Cut
    {
        internal int Floor, Ceiling, Water;
        internal bool NoFloor, NoRoof, Mouth;
    }

    private readonly SkyIslandBody _land;
    private readonly ulong _hash;
    private readonly int _x, _z, _level;
    private readonly float _reach, _height;
    private readonly float _mouthX, _mouthZ, _mouthLength, _mouthHalf, _mouthHeight;
    // The room's lobes from its middle: offset, radius and height
    private readonly (float X, float Z, float Radius, float Height)[] _lobes;
    private readonly Dictionary<(int X, int Z), Cut> _cuts = [];

    /// <summary><paramref name="land"/> with a room in it, or null when it has no place for one.</summary>
    internal static SkyIslandBody? TryCarve(SkyIslandPlan plan, SkyIslandBody land)
    {
        var island = SkyIsland.Of(plan);
        if (RuinPlacement.SkyRuinRolls(island, RuinPlacement.SkyHash(island))) return null;
        var hash = SplitMix64.Mix(plan.Hash + 80);
        var reach = Math.Clamp(plan.Size * SkyWonderConfig.RoomShare, SkyWonderConfig.RoomMinReach, SkyWonderConfig.RoomMaxReach);
        // The best few spots, the room smaller at every second try
        for (var attempt = 0; attempt < 6; attempt++, reach *= 0.9f)
        {
            if (reach < SkyWonderConfig.RoomMinReach * 0.9f) return null;
            if (FindSpot(land, SplitMix64.Mix(hash + (ulong)attempt), reach) is not { } spot) continue;
            var carver = new HollowCarver(land, SplitMix64.Mix(hash + 31 + (ulong)attempt), spot, reach);
            if (carver.Carve() is { } hollow) return hollow;
        }

        return null;
    }

    private readonly record struct Spot(int X, int Z, int Level, float MouthAngle, float MouthDistance);

    // The spot of all tried whose rock reaches farthest round it, short of a mouth's length from open sky on one side
    private static Spot? FindSpot(SkyIslandBody land, ulong hash, float reach)
    {
        Spot? best = null;
        var bestScore = 0f;
        var height = HeightOf(reach);
        var needed = (int)(height * 0.75f) + SkyWonderConfig.RoomRoof + SkyWonderConfig.RoomBase;
        for (var attempt = 0; attempt < SkyWonderConfig.HollowTries; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt);
            var x = land.MinX + (int)(SplitMix64.Unit(roll, 0) * (land.MaxX - land.MinX + 1));
            var z = land.MinZ + (int)(SplitMix64.Unit(roll, 1) * (land.MaxZ - land.MinZ + 1));
            if (!land.TryTop(x, z, out var span) || span.Top - span.Bottom + 1 < needed) continue;
            var lowest = span.Bottom + SkyWonderConfig.RoomBase;
            var highest = span.Top - SkyWonderConfig.RoomRoof - (int)(height * 0.75f);
            var level = lowest + (int)(MathF.Sqrt(SplitMix64.Unit(roll, 2)) * (highest - lowest + 1));
            var score = 0f;
            float mouth = float.MaxValue, angle = 0f;
            for (var i = 0; i < Directions; i++)
            {
                var toward = i * MathF.Tau / Directions;
                var rock = RockToward(land, x, z, level + 3, toward, (int)reach + SkyWonderConfig.MouthMaxLength + 2);
                score += MathF.Min(rock, reach) / reach;
                if (rock >= mouth || rock > reach + SkyWonderConfig.MouthMaxLength || !IsOpenBeyond(land, x, z, level, toward, rock)) continue;
                (mouth, angle) = (rock, toward);
            }

            if (mouth == float.MaxValue || score <= bestScore || score < Directions * 0.72f) continue;
            (best, bestScore) = (new Spot(x, z, level, angle, mouth), score);
        }

        return best;
    }

    private static float HeightOf(float reach) =>
        Math.Clamp(reach * SkyWonderConfig.RoomHeightShare, SkyWonderConfig.RoomMinHeight, SkyWonderConfig.RoomMaxHeight);

    // How far the rock runs from (x, z) along a direction in one row
    private static int RockToward(SkyIslandBody land, int x, int z, int y, float angle, int most)
    {
        float dx = MathF.Cos(angle), dz = MathF.Sin(angle);
        for (var i = 1; i < most; i++)
            if (!IsRock(land, x + (int)MathF.Round(dx * i), z + (int)MathF.Round(dz * i), y)) return i;
        return most;
    }

    // Whether past the flank lies open sky, not a gully with land across it
    private static bool IsOpenBeyond(SkyIslandBody land, int x, int z, int level, float angle, int from)
    {
        float dx = MathF.Cos(angle), dz = MathF.Sin(angle);
        for (var i = from + 3; i <= from + 16; i++)
        for (var y = level + 2; y <= level + 8; y += 3)
            if (IsRock(land, x + (int)MathF.Round(dx * i), z + (int)MathF.Round(dz * i), y)) return false;
        return true;
    }

    private static bool IsRock(SkyIslandBody land, int x, int z, int y)
    {
        foreach (ref readonly var span in land.At(x, z))
            if (y >= span.Bottom && y <= span.Top) return true;
        return false;
    }

    private HollowCarver(SkyIslandBody land, ulong hash, in Spot spot, float reach)
    {
        (_land, _hash, _x, _z, _level, _reach) = (land, hash, spot.X, spot.Z, spot.Level, reach);
        _height = HeightOf(reach);
        (_mouthX, _mouthZ) = (MathF.Cos(spot.MouthAngle), MathF.Sin(spot.MouthAngle));
        _mouthLength = spot.MouthDistance + 10f;
        _mouthHalf = MathUtils.Lerp(SkyWonderConfig.MouthMinHalf, SkyWonderConfig.MouthMaxHalf, Roll(0));
        _mouthHeight = MathF.Min(_height, MathUtils.Lerp(SkyWonderConfig.MouthMinHeight, SkyWonderConfig.MouthMaxHeight, Roll(1)));

        // A main lobe and two smaller ones to the sides of the mouth, so the room bends out of sight
        var side = spot.MouthAngle + MathF.PI * MathUtils.Lerp(0.45f, 0.75f, Roll(2));
        var other = spot.MouthAngle - MathF.PI * MathUtils.Lerp(0.5f, 0.95f, Roll(3));
        _lobes =
        [
            (0f, 0f, reach * 0.78f, _height),
            Lobe(side, 0.62f, MathUtils.Lerp(0.42f, 0.56f, Roll(4)), 0.8f),
            Lobe(other, 0.66f, MathUtils.Lerp(0.38f, 0.5f, Roll(5)), 0.7f),
        ];

        (float, float, float, float) Lobe(float angle, float at, float radius, float height) =>
            (MathF.Cos(angle) * reach * at, MathF.Sin(angle) * reach * at, reach * radius, _height * height);
    }

    private float Roll(int index) => SplitMix64.Unit(_hash, index);

    private SkyIslandBody? Carve()
    {
        CutRoom();
        if (_cuts.Count < SkyWonderConfig.RoomMinFloor) return null;
        if (Roll(6) < SkyWonderConfig.BellyChance) OpenBelly();
        var skylight = Roll(7) < SkyWonderConfig.SkylightChance ? OpenRoof() : null;
        DigPool(skylight);
        return Finish();
    }

    // The floor and the ceiling of every column of the room and its mouth
    private void CutRoom()
    {
        var reach = (int)MathF.Ceiling(_reach * 1.25f + _mouthLength);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            int x = _x + dx, z = _z + dz;
            if (_land.At(x, z).IsEmpty) continue;
            var wobble = SkyIslands.OutlineNoise.GetNoise(x * 3f, z * 3f);
            var (room, share) = RoomHeight(dx, dz, 1f + 0.16f * wobble);
            var mouth = MouthHeight(dx, dz, 1f + 0.12f * wobble);
            var height = MathF.Max(room, mouth);
            if (height < 3f) continue;

            // The floor lies in low waves and climbs a little at the walls; the mouth's stays low, so the way in is level
            var swell = SkyIslands.TopNoise.GetNoise(x * 1.7f, z * 1.7f);
            var climb = room > 0f ? 3f * MathUtils.SmoothStep(0.55f, 1f, share) : 0f;
            if (mouth > 0f) climb *= 1f - MathUtils.SmoothStep(3f, 7f, mouth);
            var floor = _level + (int)MathF.Round(climb + 0.9f * swell);
            var ceiling = _level + (int)MathF.Round(height + 1.6f * wobble) + 1;
            if (ceiling - floor - 1 < SkyIslandBodyConfig.MinSpanGap) continue;
            _cuts[(x, z)] = new Cut { Floor = floor, Ceiling = ceiling, Water = floor, Mouth = mouth > room };
        }
    }

    // The room's height over its level at an offset from its middle and how near the wall that is, 0 height outside
    private (float Height, float Share) RoomHeight(float dx, float dz, float wobble)
    {
        float height = 0f, nearest = 1f;
        foreach (var (x, z, radius, high) in _lobes)
        {
            var share = MathF.Sqrt((dx - x) * (dx - x) + (dz - z) * (dz - z)) / (radius * wobble);
            if (share >= 1f) continue;
            nearest = MathF.Min(nearest, share);
            height = MathF.Max(height, high * MathF.Pow(1f - MathF.Pow(share, 2.4f), 0.5f));
        }

        return (height, nearest);
    }

    private float MouthHeight(float dx, float dz, float wobble)
    {
        var along = dx * _mouthX + dz * _mouthZ;
        if (along < 0f || along > _mouthLength) return 0f;
        var half = _mouthHalf * MathUtils.Lerp(1f, SkyWonderConfig.MouthFlare, along / _mouthLength) * wobble;
        var share = MathF.Abs(dx * _mouthZ - dz * _mouthX) / half;
        return share >= 1f ? 0f : _mouthHeight * MathF.Pow(1f - MathF.Pow(share, 2.6f), 0.5f);
    }

    // A hole in the floor where the rock under it is thin, off the way in
    private void OpenBelly()
    {
        var radius = MathUtils.Lerp(SkyWonderConfig.BellyMinRadius, SkyWonderConfig.BellyMaxRadius, Roll(8));
        if (PickShaft(9, radius, underFloor: true) is not { } at) return;
        foreach (var (x, z) in Disc(at.X, at.Z, radius))
            if (_cuts.TryGetValue((x, z), out var cut)) _cuts[(x, z)] = cut with { NoFloor = true };
    }

    private (int X, int Z)? OpenRoof()
    {
        var radius = MathUtils.Lerp(SkyWonderConfig.SkylightMinRadius, SkyWonderConfig.SkylightMaxRadius, Roll(10));
        if (PickShaft(11, radius, underFloor: false) is not { } at) return null;
        foreach (var (x, z) in Disc(at.X, at.Z, radius))
            if (_cuts.TryGetValue((x, z), out var cut)) _cuts[(x, z)] = cut with { NoRoof = true };
        return at;
    }

    // The columns of a disc with a bent rim
    private static IEnumerable<(int X, int Z)> Disc(int x, int z, float radius)
    {
        var reach = (int)MathF.Ceiling(radius * 1.2f);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
            if (MathF.Sqrt(dx * dx + dz * dz) < radius * (1f + 0.2f * SkyIslands.OutlineNoise.GetNoise((x + dx) * 5f, (z + dz) * 5f)))
                yield return (x + dx, z + dz);
    }

    // The middle of a hole through the thinnest rock of a few spots in the room, or null where all is too thick
    private (int X, int Z)? PickShaft(int salt, float radius, bool underFloor)
    {
        (int X, int Z)? best = null;
        var least = SkyWonderConfig.ShaftMaxLength + 1;
        for (var i = 0; i < 16; i++)
        {
            var roll = SplitMix64.Mix(_hash + (ulong)(salt * 100 + i));
            var angle = SplitMix64.Unit(roll, 0) * MathF.Tau;
            var away = MathF.Sqrt(SplitMix64.Unit(roll, 1)) * _reach * 0.7f;
            int x = _x + (int)(MathF.Cos(angle) * away), z = _z + (int)(MathF.Sin(angle) * away);
            if (!IsWhole(x, z, (int)radius + 2, out var cut)) continue;
            foreach (ref readonly var span in _land.At(x, z))
            {
                if (span.Bottom > cut.Floor || span.Top < cut.Ceiling) continue;
                var rock = underFloor ? cut.Floor - span.Bottom + 1 : span.Top - cut.Ceiling + 1;
                if (rock >= least) continue;
                (best, least) = ((x, z), rock);
            }
        }

        return best;
    }

    // Whether the room holds a square of columns with floor and roof, none of them the mouth's
    private bool IsWhole(int x, int z, int half, out Cut middle)
    {
        middle = default;
        for (var dx = -half; dx <= half; dx += half)
        for (var dz = -half; dz <= half; dz += half)
            if (!_cuts.TryGetValue((x + dx, z + dz), out var cut) || cut.Mouth || cut.NoFloor || cut.NoRoof) return false;
        middle = _cuts[(x, z)];
        return true;
    }

    // A pool sunk into the floor, under the hole in the roof where there is one: its water stands at the lowest floor of
    // the ring round it, so it cannot spill
    private void DigPool((int X, int Z)? skylight)
    {
        const float ring = 1.6f;
        var radius = MathUtils.Lerp(SkyWonderConfig.RoomPoolMinRadius, SkyWonderConfig.RoomPoolMaxRadius, Roll(12));
        for (var attempt = 0; attempt < 14; attempt++, radius = MathF.Max(SkyWonderConfig.RoomPoolMinRadius, radius * 0.94f))
        {
            var roll = SplitMix64.Mix(_hash + (ulong)(1300 + attempt));
            var angle = SplitMix64.Unit(roll, 0) * MathF.Tau;
            var away = MathF.Sqrt(SplitMix64.Unit(roll, 1)) * _reach * 0.6f;
            var at = attempt == 0 && skylight is { } lit ? lit : (X: _x + (int)(MathF.Cos(angle) * away), Z: _z + (int)(MathF.Sin(angle) * away));
            if (TryPool(at.X, at.Z, radius, ring)) return;
        }
    }

    private bool TryPool(int x, int z, float radius, float ring)
    {
        var reach = (int)MathF.Ceiling(radius + ring);
        var level = int.MaxValue;
        for (var pass = 0; pass < 2; pass++)
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            var d = MathF.Sqrt(dx * dx + dz * dz);
            if (d >= radius + ring) continue;
            var key = (x + dx, z + dz);
            if (pass == 0)
            {
                if (!_cuts.TryGetValue(key, out var cut) || cut.NoFloor || cut.Mouth || !HasBase(key, cut.Floor)) return false;
                level = Math.Min(level, cut.Floor);
                continue;
            }

            var share = d / (radius * (1f + 0.14f * SkyIslands.OutlineNoise.GetNoise((x + dx) * 4f, (z + dz) * 4f) - 0.14f));
            if (share >= 1f) continue;
            var depth = 1 + (int)((SkyWonderConfig.RoomPoolDepth - 0.01f) * (1f - share * share));
            _cuts[key] = _cuts[key] with { Floor = level - depth, Water = level };
        }

        return true;
    }

    // Whether the rock under a floor is thick enough to hold a pool
    private bool HasBase((int X, int Z) at, int floor)
    {
        foreach (ref readonly var span in _land.At(at.X, at.Z))
            if (span.Bottom <= floor - SkyWonderConfig.RoomPoolDepth - 3 && span.Top >= floor) return true;
        return false;
    }

    // The columns split into the rock under the room and the rock over it, with the room that is left
    private SkyIslandBody? Finish()
    {
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (var (x, z) in _cuts.Keys)
        {
            (minX, maxX) = (Math.Min(minX, x), Math.Max(maxX, x));
            (minZ, maxZ) = (Math.Min(minZ, z), Math.Max(maxZ, z));
        }

        int sizeX = maxX - minX + 1, sizeZ = maxZ - minZ + 1;
        var floor = new short[sizeX * sizeZ];
        var ceiling = new short[sizeX * sizeZ];
        Array.Fill(floor, SkyRoom.None);
        Array.Fill(ceiling, SkyRoom.None);
        var columns = new Dictionary<(int, int), SkySpan[]>(_cuts.Count);
        var parts = new List<SkySpan>(SkyIslandBodyConfig.MaxSpansPerColumn);
        var floors = 0;
        foreach (var ((x, z), cut) in _cuts)
        {
            parts.Clear();
            var i = (x - minX) * sizeZ + z - minZ;
            foreach (ref readonly var span in _land.At(x, z)) Split(parts, span, cut, ref floor[i], ref ceiling[i]);
            if (parts.Count > SkyIslandBodyConfig.MaxSpansPerColumn) return null;
            if (floor[i] != SkyRoom.None) floors++;
            columns[(x, z)] = parts.ToArray();
        }

        if (floors < SkyWonderConfig.RoomMinFloor) return null;
        var toFlank = _mouthLength - 10f;
        var room = new SkyRoom(minX, minZ, sizeX, sizeZ, floor, ceiling)
        {
            Middle = (_x, _level, _z),
            Mouth = (_x + (int)(_mouthX * toFlank), _level, _z + (int)(_mouthZ * toFlank)),
            Outward = (_mouthX, _mouthZ),
        };
        return _land.Carved(SkyIslandFeature.Hollow, _x, _z, room, columns);
    }

    // One span of a column with the room's rows taken out: a floor or a roof too thin to be rock goes with them
    private static void Split(List<SkySpan> parts, in SkySpan span, in Cut cut, ref short floor, ref short ceiling)
    {
        if (span.Top <= cut.Floor || span.Bottom >= cut.Ceiling)
        {
            parts.Add(span);
            return;
        }

        const int thin = 3;
        // Rock over the mouth thins to nothing at the flank, so the room's own roof is kept thicker than that
        var roof = cut.Ceiling;
        if (!cut.Mouth && !cut.NoRoof && span.Top - roof + 1 is > 0 and < SkyWonderConfig.RoomRoof)
            roof = Math.Max(cut.Floor + SkyIslandBodyConfig.MinSpanGap + 1, span.Top - SkyWonderConfig.RoomRoof + 1);
        if (!cut.NoFloor && cut.Floor - span.Bottom + 1 >= thin)
        {
            parts.Add(new SkySpan(span.Bottom, (short)cut.Floor, (short)cut.Water));
            floor = (short)cut.Floor;
        }

        if (cut.NoRoof || span.Top - roof + 1 < thin) return;
        parts.Add(new SkySpan((short)roof, span.Top, span.Water));
        ceiling = (short)roof;
    }
}
