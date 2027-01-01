using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Effects.Water.Shores;

/// <summary>
/// Works out one tile of the shore field from the still surfaces in and round it (<see cref="Level"/>, <see cref="Fluid"/>):
/// how far each column is from the edge, how strong the waves are there and what they can wash over. A column's result depends
/// on nothing farther off than <see cref="Halo"/>, so tiles meet without a seam. GL-free.
/// </summary>
public sealed class ShoreSolver
{
    /// <summary>Columns along a tile, as along a chunk.</summary>
    public const int Tile = 16;

    /// <summary>Columns round the tile the solver looks at.</summary>
    public const int Halo = 20;

    /// <summary>Columns along the ground it looks at.</summary>
    public const int Span = Tile + 2 * Halo;

    /// <summary>The <see cref="Level"/> of a column with no surface.</summary>
    public const int NoLevel = int.MinValue;

    /// <summary>How far from the edge the field reaches, out on the fluid and in on the land.</summary>
    public const int FluidReach = 10, LandReach = 4;

    /// <summary>How many blocks in from the edge a wave can spill at most.</summary>
    public const int SpillReach = 3;

    // Room is spread over the fluid from its widest parts, losing RoomLoss a step. With the cap on it (so much over the room
    // that has no waves), what comes from farther than RoomSteps is under that room and counts for nothing
    private const float RoomOverNone = 5.4f, RoomLoss = 0.5f;
    private const int RoomSteps = 11;

    private static readonly (int X, int Z)[] Ways = [(-1, 0), (1, 0), (0, -1), (0, 1)];

    private readonly bool[] _mask = new bool[Span * Span];
    private readonly float[] _distance = new float[Span * Span];
    private readonly int[] _nearest = new int[Span * Span];
    private readonly int[] _row = new int[Span * Span];
    private readonly float[] _room = new float[Span * Span];
    private readonly byte[] _ring = new byte[Span * Span];
    private readonly float[] _landDistance = new float[Tile * Tile];
    private readonly List<(int Level, byte Fluid)> _bodies = [];

    /// <summary>The row of each column's surface cell, or <see cref="NoLevel"/>, and the number of its fluid; by
    /// <see cref="IndexOf"/>.</summary>
    public int[] Level { get; } = new int[Span * Span];
    public byte[] Fluid { get; } = new byte[Span * Span];

    /// <summary>The <see cref="ShoreProfile.Room"/> of each fluid by its number.</summary>
    public Vector2[] Rooms { get; } = new Vector2[ShoreFluids.Max];

    /// <summary>The tile's columns after <see cref="Solve"/>, by x * <see cref="Tile"/> + z.</summary>
    public ShoreColumn[] Columns { get; } = new ShoreColumn[Tile * Tile];

    /// <summary>The walls beside the tile's fluid after <see cref="Solve"/>.</summary>
    public List<ShoreWall> Walls { get; } = [];

    public ShoreSolver() => Array.Fill(Rooms, new Vector2(ShoreConfig.RoomNone, ShoreConfig.RoomFull));

    /// <summary>The index of the column (x, z) counted from the tile's corner, from -<see cref="Halo"/> on.</summary>
    public static int IndexOf(int x, int z) => (x + Halo) * Span + z + Halo;

    /// <summary>Fills <see cref="Columns"/>; <paramref name="ground"/> tells what stands at (x, level, z) from the tile's corner.
    /// Whether any of them has waves.</summary>
    public bool Solve(Func<int, int, int, ShoreGround> ground)
    {
        Array.Fill(Columns, ShoreColumn.None);
        Array.Fill(_landDistance, float.PositiveInfinity);
        _bodies.Clear();
        Walls.Clear();
        for (var i = 0; i < Level.Length; i++)
            if (Level[i] != NoLevel && !_bodies.Contains((Level[i], Fluid[i]))) _bodies.Add((Level[i], Fluid[i]));

        var any = false;
        foreach (var (level, fluid) in _bodies)
        {
            for (var i = 0; i < _mask.Length; i++) _mask[i] = Level[i] == level && Fluid[i] == fluid;
            FindNearest(seed: false, FluidReach);
            if (!SpreadRoom(Rooms[fluid].X)) continue;
            any |= SolveFluid(level, fluid, ground);
            FindRings(level, ground);
            FindNearest(seed: true, LandReach);
            any |= SolveLand(level, fluid);
        }

        return any;
    }

    private bool SolveFluid(int level, byte fluid, Func<int, int, int, ShoreGround> ground)
    {
        var any = false;
        for (var x = 0; x < Tile; x++)
        for (var z = 0; z < Tile; z++)
        {
            var i = IndexOf(x, z);
            if (!_mask[i]) continue;
            // As strong as at the shore before it, where there is less room by the way there
            var strength = StrengthOf(_room[i] - RoomLoss * (MathF.Min(_distance[i], Rooms[fluid].X + RoomOverNone) - 1f), fluid);
            var edge = _nearest[i];
            var beside = edge < 0 ? ShoreGround.Blocked : ground(edge / Span - Halo, level, edge % Span - Halo);
            if (beside == ShoreGround.None) strength = 0f;
            Columns[x * Tile + z] = new ShoreColumn(MathF.Min(_distance[i], FluidReach) - 0.5f, strength,
                beside == ShoreGround.Level ? 1f : 0f, level, fluid, false);
            any |= strength > 0f;
            if (strength > 0f && _distance[i] < 1.5f) FindWalls(x, z, level, fluid, ground);
        }

        return any;
    }

    private void FindWalls(int x, int z, int level, byte fluid, Func<int, int, int, ShoreGround> ground)
    {
        foreach (var (dx, dz) in Ways)
        {
            if (_mask[IndexOf(x + dx, z + dz)]) continue;
            var beside = ground(x + dx, level, z + dz);
            if (beside is not (ShoreGround.LowWall or ShoreGround.Wall)) continue;
            var isLow = beside == ShoreGround.LowWall;
            Walls.Add(new ShoreWall(x, z, dx, dz, level, fluid, isLow, isLow && IsFirstAt(x + dx, z + dz, -dx, -dz)));
        }
    }

    // Of the faces of a wall with fluid before them, whether this is the first
    private bool IsFirstAt(int x, int z, int wayX, int wayZ)
    {
        foreach (var (dx, dz) in Ways)
        {
            if ((dx, dz) == (wayX, wayZ)) return true;
            if (_mask[IndexOf(x + dx, z + dz)]) return false;
        }

        return true;
    }

    private bool SolveLand(int level, byte fluid)
    {
        var any = false;
        for (var x = 0; x < Tile; x++)
        for (var z = 0; z < Tile; z++)
        {
            var i = IndexOf(x, z);
            var at = x * Tile + z;
            if (_mask[i] || Level[i] != NoLevel || _nearest[i] < 0 || _distance[i] >= _landDistance[at]) continue;
            _landDistance[at] = _distance[i];
            var strength = StrengthOf(_room[_nearest[i]], fluid);
            var washed = _ring[i] != 0;
            Columns[at] = new ShoreColumn(0.5f - _distance[i], strength, washed ? 1f : 0f, level, fluid, washed && strength > 0f);
            any |= strength > 0f;
        }

        return any;
    }

    private float StrengthOf(float room, byte fluid) => MathUtils.SmoothStep(Rooms[fluid].X, Rooms[fluid].Y, room);

    // For each column whose mask is not `seed`, the nearest one whose mask is, within `reach`: first along z, then over the rows
    private void FindNearest(bool seed, int reach)
    {
        for (var x = 0; x < Span; x++)
        {
            var last = -Span;
            for (var z = 0; z < Span; z++)
            {
                if (_mask[x * Span + z] == seed) last = z;
                _row[x * Span + z] = z - last;
            }

            last = 2 * Span;
            for (var z = Span - 1; z >= 0; z--)
            {
                if (_mask[x * Span + z] == seed) last = z;
                if (last - z < _row[x * Span + z]) _row[x * Span + z] = z - last;
            }
        }

        for (var x = 0; x < Span; x++)
        for (var z = 0; z < Span; z++)
        {
            var i = x * Span + z;
            _nearest[i] = -1;
            _distance[i] = reach;
            if (_mask[i] == seed) continue;
            var best = reach * reach + 1;
            for (var nx = Math.Max(0, x - reach); nx <= Math.Min(Span - 1, x + reach); nx++)
            {
                // z less the seed's z
                var back = _row[nx * Span + z];
                var square = (nx - x) * (nx - x) + back * back;
                if (square >= best) continue;
                best = square;
                _nearest[i] = nx * Span + z - back;
            }

            if (_nearest[i] >= 0) _distance[i] = MathF.Sqrt(best);
        }
    }

    // How roomy the body is near each of its columns; false when no part of it has more room than `none`, so no waves
    private bool SpreadRoom(float none)
    {
        const int low = Halo - RoomSteps, high = Halo + Tile + RoomSteps;
        Array.Clear(_room);
        var most = 0f;
        for (var x = low; x < high; x++)
        for (var z = low; z < high; z++)
        {
            var i = x * Span + z;
            if (_mask[i]) most = MathF.Max(most, _room[i] = MathF.Min(_distance[i], none + RoomOverNone));
        }

        if (most <= none) return false;
        for (var changed = true; changed;)
        {
            changed = false;
            for (var x = low; x < high; x++)
            for (var z = low; z < high; z++) changed |= Take(x, z, -1);
            for (var x = high - 1; x >= low; x--)
            for (var z = high - 1; z >= low; z--) changed |= Take(x, z, 1);
        }

        return true;

        // Room from the four neighbors a sweep has already been to
        bool Take(int x, int z, int way)
        {
            var i = x * Span + z;
            if (!_mask[i]) return false;
            var room = MathF.Max(MathF.Max(_room[i + way], _room[i + way * Span]),
                MathF.Max(_room[i + way * (Span + 1)], _room[i + way * (Span - 1)])) - RoomLoss;
            if (room <= _room[i]) return false;
            _room[i] = room;
            return true;
        }
    }

    // The land a wave can get to: level ground beside the fluid, then level ground beside that
    private void FindRings(int level, Func<int, int, int, ShoreGround> ground)
    {
        Array.Clear(_ring);
        for (byte ring = 1; ring <= SpillReach; ring++)
            for (var x = -SpillReach; x < Tile + SpillReach; x++)
            for (var z = -SpillReach; z < Tile + SpillReach; z++)
            {
                var i = IndexOf(x, z);
                if (_mask[i] || _ring[i] != 0) continue;
                if (!From(i - 1) && !From(i + 1) && !From(i - Span) && !From(i + Span)) continue;
                if (ground(x, level, z) == ShoreGround.Level) _ring[i] = ring;

                bool From(int beside) => ring == 1 ? _mask[beside] : _ring[beside] == ring - 1;
            }
    }
}
