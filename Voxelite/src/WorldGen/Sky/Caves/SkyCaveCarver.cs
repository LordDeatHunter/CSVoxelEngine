using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// Carves the caves of a large island out of its finished land, whatever feature that carries: one to three chambers at
/// different depths, winding ways between them, mouths in the flank, often a way that climbs out onto the land and a hole
/// through the belly or the roof. What rock they may take is <see cref="SkyCaveRock"/>'s word, so the ground over them stays
/// thick enough for whatever stands there and no water is let out. An island too thin, or with no way out for its caves,
/// keeps its land as it is. Pure.
/// </summary>
internal sealed class SkyCaveCarver
{
    private const int CaveRoll = 110;

    // A mouth: the node behind it, the way out, how long and steep that is
    private readonly record struct Opening(int Node, float X, float Z, int Length, float Slope);

    private readonly SkyIslandPlan _plan;
    private readonly SkyIslandBody _land;
    private readonly SkyCaveRock _rock;
    private readonly ulong _hash;
    private readonly SkyCaveKind _kind;
    private readonly SkyCaveCuts _cuts;
    private readonly SkyCavePaths _paths;
    private readonly List<SkyCaveChamber> _chambers = [];
    private readonly List<int> _nodes = [];
    private readonly List<(int X, int Y, int Z)> _openings = [];
    // Every way's middle line, a point a block
    private readonly List<(float X, float Y, float Z)> _lines = [];
    // Where in them the first mouth's way begins
    private int _entry;
    private int _ways;

    /// <summary>Whether <paramref name="plan"/> rolled caves; its land may still refuse them.</summary>
    internal static bool Rolls(SkyIslandPlan plan)
    {
        if (plan.Size < SkyCaveConfig.MinReach) return false;
        var great = MathUtils.SmoothStep(SkyCaveConfig.MinReach, SkyCaveConfig.GreatReach, plan.Size);
        return SplitMix64.Unit(SplitMix64.Mix(plan.Hash + CaveRoll), 0) < MathUtils.Lerp(SkyCaveConfig.SmallChance, SkyCaveConfig.GreatChance, great);
    }

    /// <summary><paramref name="land"/> with its caves, or the land itself where it has none.</summary>
    internal static SkyIslandBody Carve(SkyIslandPlan plan, SkyIslandBody land)
    {
        if (!Rolls(plan)) return land;
        var rock = new SkyCaveRock(land);
        if (rock.Nodes.Count == 0) return land;
        var shares = land.Biome == SkyBiome.FrostHighland ? SkyCaveConfig.FrostKindShares : SkyCaveConfig.KindShares;
        var kind = (SkyCaveKind)DynamicGroundCover.WeightedPick(SplitMix64.Unit(SplitMix64.Mix(plan.Hash + CaveRoll), 1), shares);
        for (var attempt = 1; attempt <= SkyCaveConfig.Attempts; attempt++)
        {
            // Rock that held no other kind may still hold a low hall
            if (attempt == SkyCaveConfig.Attempts) kind = SkyCaveKind.Cavern;
            if (new SkyCaveCarver(plan, land, rock, kind, SplitMix64.Mix(plan.Hash + (ulong)(CaveRoll + attempt))).Carve() is { } carved) return carved;
        }

        return land;
    }

    private SkyCaveCarver(SkyIslandPlan plan, SkyIslandBody land, SkyCaveRock rock, SkyCaveKind kind, ulong hash)
    {
        (_plan, _land, _rock, _kind, _hash) = (plan, land, rock, kind, hash);
        _cuts = new SkyCaveCuts(land);
        _paths = new SkyCavePaths(rock, _chambers, _cuts.IsTaken, SplitMix64.Mix(hash + 1), _kind == SkyCaveKind.Fissure ? 2.4f : 3.4f);
    }

    private float Roll(int index) => SplitMix64.Unit(_hash, index);

    private SkyIslandBody? Carve()
    {
        DigChambers();
        if (_chambers.Count == 0) return null;
        var flanks = Math.Min(SkyCaveConfig.MaxFlanks, 1 + (int)(_plan.Size / SkyCaveConfig.FlankReach + Roll(10) - 0.5f));
        for (var i = 0; i < flanks; i++) Open(20 + i, climbs: false);
        if (Roll(11) < SkyCaveConfig.RampChance || _openings.Count == 0) Open(30, climbs: true);
        if (_openings.Count == 0) return null;

        _cuts.Join();
        _cuts.Grade();
        // What hangs under an island wants its underside whole
        if (Roll(12) < SkyCaveConfig.BellyChance && SkyIslandFeatures.HangOf(_plan.Rolled) == 0) Pierce(40, down: true);
        if (Roll(13) < SkyCaveConfig.SkylightChance) Pierce(60, down: false);
        for (var i = 0; i < _chambers.Count; i++)
            if (Roll(14 + i) < SkyCaveConfig.PoolChance) DigPool(_chambers[i], 100 + 20 * i);
        return Finish();
    }

    // --- Chambers and the ways between them ---

    private void DigChambers()
    {
        var size = _plan.Size;
        var most = size >= SkyCaveConfig.ThreeChamberReach ? 3 : size >= SkyCaveConfig.TwoChamberReach ? 2 : 1;
        if (most < 3 && Roll(1) < SkyCaveConfig.ExtraChamberChance) most++;
        // A chamber more is tried twice, the second time a small one
        for (var i = 0; i < 2 * most - 1 && _chambers.Count < most; i++)
        {
            var again = i >= most;
            var kind = again || i > 0 && Roll(2 + i) < SkyCaveConfig.PocketChance ? SkyCaveKind.CrystalPocket : _kind;
            if (SkyCaveChambers.Find(_rock, kind, size, SplitMix64.Mix(_hash + 200 + (ulong)i), _chambers) is not var (chamber, node)) continue;
            _chambers.Add(chamber);
            var way = _nodes.Count > 0 ? WayToNearest(node) : null;
            if (_nodes.Count > 0 && way == null)
            {
                _chambers.RemoveAt(_chambers.Count - 1);
                continue;
            }

            if (way != null) Dig(way, 0);
            _nodes.Add(node);
            Hollow(chamber);
        }

        // A second way round, so a large system is no dead end
        if (_chambers.Count == 3 && Roll(6) < SkyCaveConfig.LoopChance && _paths.Find(_nodes[2], _nodes[0]) is { } loop) Dig(loop, 0);
    }

    // The way from a node to the nearest dug chamber that it reaches, or null
    private List<(float X, float Y, float Z)>? WayToNearest(int node)
    {
        var from = _rock.CellOf(node);
        var nearest = Enumerable.Range(0, _nodes.Count)
            .OrderBy(i => Square(_chambers[i].X - from.X) + Square(_chambers[i].Z - from.Z) + 4f * Square(_chambers[i].Y - from.Y));
        foreach (var i in nearest)
            if (_paths.Find(node, _nodes[i]) is { } way) return way;
        return null;
    }

    private void Hollow(SkyCaveChamber chamber)
    {
        var way = ++_ways;
        var reach = (int)MathF.Ceiling(chamber.Radius * 1.2f);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            int x = chamber.X + dx, z = chamber.Z + dz;
            var bend = SkyIslands.OutlineNoise.GetNoise(x * 3f, z * 3f + chamber.Y * 7f);
            var (height, share) = chamber.At(dx, dz, 1f + 0.15f * bend);
            if (height <= 0f) continue;
            var swell = SkyIslands.TopNoise.GetNoise(x * 1.7f, z * 1.7f + chamber.Y * 5f);
            float floor = 0.8f * swell + 2f * MathUtils.SmoothStep(0.6f, 1f, share), ceiling = height + 1.3f * bend;
            if (!StandClear(chamber, dx, dz, ref floor, ref ceiling)) continue;
            _cuts.Add(x, z, new SkyCaveCuts.Cut
            {
                Floor = chamber.Y + (int)MathF.Round(floor), Ceiling = chamber.Y + 1 + (int)MathF.Round(ceiling), Way = way,
                Chamber = true,
            });
        }
    }

    // False in a pillar; round its foot the floor climbs and the ceiling sinks
    private static bool StandClear(SkyCaveChamber chamber, int dx, int dz, ref float floor, ref float ceiling)
    {
        foreach (var (px, pz, radius) in chamber.Pillars)
        {
            var off = MathF.Sqrt(Square(dx - px) + Square(dz - pz)) - radius;
            if (off < 0f) return false;
            if (off < 1.5f) (floor, ceiling) = (MathF.Max(floor, 0.6f), ceiling - 1.6f);
        }

        return true;
    }

    // --- Openings ---

    private void Open(int salt, bool climbs)
    {
        var found = new List<(float Score, Opening Opening)>();
        for (var attempt = 0; attempt < SkyCaveConfig.OpeningTries; attempt++)
        {
            var roll = SplitMix64.Mix(SplitMix64.Mix(_hash + (ulong)salt) + (ulong)attempt);
            var node = _rock.Nodes[(int)(SplitMix64.Mix(roll) % (ulong)_rock.Nodes.Count)];
            var at = _rock.CellOf(node);
            var angle = SplitMix64.Unit(roll, 1) * MathF.Tau;
            float dx = MathF.Cos(angle), dz = MathF.Sin(angle);
            if (!_paths.IsFree(at)) continue;
            var slope = climbs ? MathUtils.Lerp(SkyCaveConfig.RampMinSlope, SkyCaveConfig.RampMaxSlope, SplitMix64.Unit(roll, 2)) : 0f;
            var length = climbs ? _rock.ToLand(at.X, at.Y, at.Z, dx, dz, slope) : _rock.ToFlank(at.X, at.Y, at.Z, dx, dz);
            if (length == 0) continue;
            var (ox, oy, oz) = (at.X + dx * length, at.Y + slope * length, at.Z + dz * length);
            var apart = 48f;
            foreach (var other in _openings) apart = MathF.Min(apart, MathF.Sqrt(Square(ox - other.X) + Square(oy - other.Y) + Square(oz - other.Z)));
            if (apart < SkyCaveConfig.OpeningSpacing || IsBesideTerrace(ox, oy, oz)) continue;
            found.Add((10f * SplitMix64.Unit(roll, 3) - 0.7f * length + 0.4f * apart, new Opening(node, dx, dz, length, slope)));
        }

        foreach (var (_, opening) in found.OrderByDescending(f => f.Score).Take(3))
        {
            if (WayToNearest(opening.Node) is not { } way) continue;
            DigMouth(opening, way, climbs);
            return;
        }
    }

    // No cave opens on a waystone terrace, nor in the ground the way down to it starts from
    private bool IsBesideTerrace(float x, float y, float z) => _land.Feature == SkyIslandFeature.Terrace
        && Array.Exists(_land.Platforms!, site => site.IsBeside(x, y, z, SkyCaveConfig.TerraceClearance));

    private void DigMouth(in Opening opening, List<(float X, float Y, float Z)> way, bool climbs)
    {
        var (x, y, z) = _rock.CellOf(opening.Node);
        // From outside the flank in; a way up ends on the land
        var outside = opening.Length + (climbs ? 1 : 5);
        var line = new List<(float X, float Y, float Z)>();
        for (float i = outside; i > 1f; i -= 4f)
            line.Add((x + opening.X * i, y + opening.Slope * MathF.Min(i, opening.Length), z + opening.Z * i));
        line.AddRange(way);
        _openings.Add(((int)MathF.Round(x + opening.X * opening.Length), (int)MathF.Round(y + opening.Slope * opening.Length),
            (int)MathF.Round(z + opening.Z * opening.Length)));
        if (_openings.Count == 1) _entry = _lines.Count;
        Dig(line, outside);
    }

    // --- Ways ---

    // Cuts a way along its line, open to the sky over the first blocks of it
    private void Dig(List<(float X, float Y, float Z)> way, int open)
    {
        var line = Smooth(way, _kind == SkyCaveKind.Fissure ? 1 : 2);
        _lines.AddRange(line);
        var id = ++_ways;
        var roll = SplitMix64.Unit(SplitMix64.Mix(_hash + 300 + (ulong)id), 0);
        var (half, high) = _kind switch
        {
            SkyCaveKind.WindTube => (MathUtils.Lerp(2.3f, 3.2f, roll), 5f),
            SkyCaveKind.Fissure => (MathUtils.Lerp(1.9f, 2.6f, roll), 8f),
            SkyCaveKind.Cavern => (MathUtils.Lerp(2.7f, 3.4f, roll), 4.6f),
            _ => (MathUtils.Lerp(1.9f, 2.5f, roll), 4.6f),
        };
        for (var i = 0; i < line.Count; i++)
        {
            var (px, py, pz) = line[i];
            var mouth = open == 0 ? 0f : MathUtils.Clamp01(1.2f - i / (float)open);
            var width = half * (1f + 0.22f * SkyIslands.OutlineNoise.GetNoise(px * 4f, pz * 4f + py * 4f)) * MathUtils.Lerp(1f, SkyCaveConfig.MouthFlare, mouth);
            var height = MathUtils.Lerp(high, MathF.Max(high, SkyCaveConfig.MouthHeight), mouth);
            var reach = (int)MathF.Ceiling(width);
            for (var x = (int)MathF.Round(px) - reach; x <= (int)MathF.Round(px) + reach; x++)
            for (var z = (int)MathF.Round(pz) - reach; z <= (int)MathF.Round(pz) + reach; z++)
            {
                var off = MathF.Sqrt(Square(x - px) + Square(z - pz));
                if (off >= width) continue;
                var share = off / width;
                _cuts.Add(x, z, new SkyCaveCuts.Cut
                {
                    Floor = (int)MathF.Round(py + (_kind == SkyCaveKind.Fissure ? 0f : 0.7f * MathUtils.SmoothStep(0.6f, 1f, share))),
                    Ceiling = (int)MathF.Round(py + 1f + CeilingAt(height, share)),
                    Open = i <= open && open > 0, Way = id, Along = i, Off = off,
                });
            }
        }
    }

    private float CeilingAt(float height, float share) => _kind == SkyCaveKind.Fissure
        // A crack closes upward
        ? MathF.Max(3.4f, height * (1f - share))
        : MathF.Max(3f, height * MathF.Sqrt(1f - 0.75f * share * share));

    // The line with its corners cut, resampled a block apart
    private static List<(float X, float Y, float Z)> Smooth(List<(float X, float Y, float Z)> way, int rounds)
    {
        for (var round = 0; round < rounds; round++)
        {
            var cut = new List<(float X, float Y, float Z)>(way.Count * 2) { way[0] };
            for (var i = 0; i + 1 < way.Count; i++)
            {
                cut.Add(Between(way[i], way[i + 1], 0.25f));
                cut.Add(Between(way[i], way[i + 1], 0.75f));
            }

            cut.Add(way[^1]);
            way = cut;
        }

        var line = new List<(float X, float Y, float Z)> { way[0] };
        var left = 1f;
        for (var i = 0; i + 1 < way.Count; i++)
        {
            var length = MathF.Sqrt(Square(way[i + 1].X - way[i].X) + Square(way[i + 1].Z - way[i].Z));
            for (; left <= length; left += 1f) line.Add(Between(way[i], way[i + 1], left / length));
            left -= length;
        }

        return line;

        static (float, float, float) Between((float X, float Y, float Z) a, (float X, float Y, float Z) b, float t) =>
            (MathUtils.Lerp(a.X, b.X, t), MathUtils.Lerp(a.Y, b.Y, t), MathUtils.Lerp(a.Z, b.Z, t));
    }

    // --- Holes and pools, in the joined cuts ---

    // A hole through the thinnest belly under a chamber, or the thinnest roof over one, off the ways
    private void Pierce(int salt, bool down)
    {
        const int tries = 40;
        var radius = 0f;
        (int X, int Y, int Z)? best = null;
        var bestScore = float.MaxValue;
        foreach (var chamber in _chambers)
            for (var attempt = 0; attempt < tries; attempt++)
            {
                var (x, z) = SpotIn(chamber, salt * 100 + attempt, 0.9f);
                // Smaller at every try: between the ways through a chamber there is little room
                var wide = MathUtils.Lerp(SkyCaveConfig.ShaftMaxRadius, SkyCaveConfig.ShaftMinRadius, (attempt + Roll(salt)) / tries);
                var rock = RockPast(x, chamber.Y, z, down);
                // A wide hole is worth some rock
                var score = rock - 5f * wide;
                if (rock > SkyCaveConfig.ShaftMaxLength || score >= bestScore || !IsWhole(x, chamber.Y, z, wide, down)
                    || IsBesideTerrace(x, chamber.Y, z)) continue;
                (best, bestScore, radius) = ((x, chamber.Y, z), score, wide);
            }

        if (best is not { } at) return;
        var reach = (int)MathF.Ceiling(radius * 1.2f);
        // A crack over a fissure, a round hole elsewhere
        var turn = Roll(salt + 1) * MathF.Tau;
        var narrow = !down && _kind == SkyCaveKind.Fissure ? 0.55f : 1f;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            float along = dx * MathF.Cos(turn) + dz * MathF.Sin(turn), across = (dz * MathF.Cos(turn) - dx * MathF.Sin(turn)) / narrow;
            var bend = 1f + 0.2f * SkyIslands.OutlineNoise.GetNoise((at.X + dx) * 5f, (at.Z + dz) * 5f);
            if (along * along + across * across >= radius * radius * bend * bend) continue;
            var index = _cuts.Find(at.X + dx, at.Y, at.Z + dz);
            if (index < 0) continue;
            if (down) _cuts[index].NoFloor = true;
            else _cuts[index].NoRoof = true;
        }

        _openings.Add(at);
    }

    private (int X, int Z) SpotIn(SkyCaveChamber chamber, int salt, float share)
    {
        var roll = SplitMix64.Mix(_hash + (ulong)salt);
        var angle = SplitMix64.Unit(roll, 0) * MathF.Tau;
        var away = MathF.Sqrt(SplitMix64.Unit(roll, 1)) * chamber.Radius * share;
        return (chamber.X + (int)(MathF.Cos(angle) * away), chamber.Z + (int)(MathF.Sin(angle) * away));
    }

    // The rock between a chamber and the open sky under or over it, or more than any hole goes through
    private int RockPast(int x, int y, int z, bool down)
    {
        var index = _cuts.Find(x, y, z);
        var spans = _land.At(x, z);
        if (index < 0 || spans.IsEmpty) return int.MaxValue;
        if (!(down ? _cuts.IsLowest(x, z, index) : _cuts.IsHighest(index))) return int.MaxValue;
        ref readonly var span = ref spans[down ? 0 : spans.Length - 1];
        if (span.Bottom > y || span.Top < y) return int.MaxValue;
        return down ? y - span.Bottom : span.Top - _cuts[index].Ceiling;
    }

    // Whether the hole's columns all lie in the chamber and nothing lies past them; one in the floor off every way through
    // it, one in the roof clear of water
    private bool IsWhole(int x, int y, int z, float radius, bool down)
    {
        var reach = (int)MathF.Ceiling(radius);
        for (var dx = -reach; dx <= reach; dx += reach)
        for (var dz = -reach; dz <= reach; dz += reach)
            // The corners lie outside a round hole
            if ((dx == 0 || dz == 0) && RockPast(x + dx, y, z + dz, down) > SkyCaveConfig.ShaftMaxLength + 6) return false;
        return down ? IsOffWays(x, y, z, radius + 1.2f) : !_rock.IsWet(x, z, reach + 4);
    }

    // Whether no way through a chamber passes this near
    private bool IsOffWays(int x, int y, int z, float near)
    {
        foreach (var (lx, ly, lz) in _lines)
            if (MathF.Abs(ly - y) < 5f && Square(lx - x) + Square(lz - z) < near * near) return false;
        return true;
    }

    // A pool sunk into a chamber's floor: its water stands at the lowest floor of the ring round it, so it cannot spill
    private void DigPool(SkyCaveChamber chamber, int salt)
    {
        const float ring = 1.6f;
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var radius = MathUtils.Lerp(SkyCaveConfig.PoolMaxRadius, SkyCaveConfig.PoolMinRadius, (attempt + Roll(salt)) / 12f);
            var (x, z) = SpotIn(chamber, salt * 100 + attempt, 0.75f);
            if (!IsOffWays(x, chamber.Y, z, radius + 1.2f) || LevelRound(x, chamber.Y, z, radius + ring) is not { } level) continue;
            var reach = (int)MathF.Ceiling(radius);
            for (var dx = -reach; dx <= reach; dx++)
            for (var dz = -reach; dz <= reach; dz++)
            {
                var share = MathF.Sqrt(dx * dx + dz * dz) / (radius * (0.86f + 0.14f * SkyIslands.OutlineNoise.GetNoise((x + dx) * 4f, (z + dz) * 4f)));
                if (share >= 1f) continue;
                ref var cut = ref _cuts[_cuts.Find(x + dx, chamber.Y, z + dz)];
                (cut.Floor, cut.Water) = (level - 1 - (int)((SkyCaveConfig.PoolDepth - 0.01f) * (1f - share * share)), level);
            }

            return;
        }
    }

    // The lowest floor of a disc in a chamber, or null where a hole, a mouth, another cave or thin rock is in it
    private int? LevelRound(int x, int y, int z, float radius)
    {
        var level = int.MaxValue;
        var reach = (int)MathF.Ceiling(radius);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (dx * dx + dz * dz >= radius * radius) continue;
            var index = _cuts.Find(x + dx, y, z + dz);
            if (index < 0 || !_cuts.IsLowest(x + dx, z + dz, index)) return null;
            ref readonly var cut = ref _cuts[index];
            if (cut.NoFloor || cut.Open || !_rock.IsRock(x + dx, z + dz, cut.Floor - SkyCaveConfig.PoolDepth - SkyCaveConfig.ThinRock, cut.Floor)) return null;
            level = Math.Min(level, cut.Floor);
        }

        return level;
    }

    // --- The end ---

    private SkyIslandBody? Finish()
    {
        if (_cuts.Split(out var first, out var spaces) is not { } columns) return null;
        var caves = new SkyCaves(_land.MinX, _land.MinZ, _land.MaxX - _land.MinX + 1, _land.MaxZ - _land.MinZ + 1, first, spaces.ToArray())
        {
            Kind = _kind,
            Chambers = _chambers.OrderBy(c => c.Y).ToArray(),
            Openings = _openings.ToArray(),
            Ways = WayColumns(),
        };
        if (FindLanding(caves) is not { } landing || !SkyCaveWalk.ReachesAll(caves, landing)) return null;
        return _land.WithCaves(caves with { Landing = landing }, columns);
    }

    private HashSet<(int X, int Z)> WayColumns()
    {
        var columns = new HashSet<(int X, int Z)>(_lines.Count * 4);
        foreach (var (x, _, z) in _lines)
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++) columns.Add(((int)MathF.Round(x) + dx, (int)MathF.Round(z) + dz));
        return columns;
    }

    // Just inside the first mouth: the first dry floor along its way with a roof over it and room to stand
    private (int X, int Y, int Z)? FindLanding(SkyCaves caves)
    {
        for (var i = _entry; i < _lines.Count; i++)
        {
            int x = (int)MathF.Round(_lines[i].X), z = (int)MathF.Round(_lines[i].Z);
            foreach (ref readonly var space in caves.At(x, z))
                if (space.HasFloor && space.HasCeiling && Math.Abs(space.Floor - _lines[i].Y) <= 1.5f) return (x, space.Floor + 1, z);
        }

        return null;
    }

    private static float Square(float v) => v * v;
}
