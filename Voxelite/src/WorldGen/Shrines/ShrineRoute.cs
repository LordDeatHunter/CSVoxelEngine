using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// The way of one shrine, found from the bottom up: from the back of the lower shrine through the treasure room and the
/// puzzle room, then flight by flight round corners and through two or three more rooms until the ground is near, where the
/// last flight comes up in the middle of the upper shrine. Every piece is asked for its place as it is laid
/// (<see cref="ShrineLand.Holds"/>, and clear of every other piece), so a way that is finished is whole.
/// </summary>
internal sealed class ShrineRoute
{
    private const int MaxFlights = 30;
    // How many flights and steps back one way may take before it is given up
    private const int MaxTries = 90;
    // The runs between the lower shrine, the treasure room and the puzzle room
    private const int MinDoorRun = 6;
    private const int MaxDoorRun = 20;
    // Nearer than this to its aim a way turns any way it likes
    private const int AimNear = 28;

    private readonly ShrineLand _land;
    private readonly SplitMix64 _random;
    private readonly ShrineBox _bounds;
    private readonly ShrineBox _gate;
    private readonly ShrineTempleShape _shape;
    private readonly (int X, int Z) _aim;

    /// <summary>The pieces, the lowest first.</summary>
    internal List<ShrinePiece> Pieces { get; } = [];

    /// <summary>The frame of the upper shrine, its origin the end of the last flight.</summary>
    internal ShrineFrame Temple { get; private set; }

    internal ShrineRoute(ShrineLand land, ulong hash, in ShrineBox bounds, in ShrineBox gate, ShrineTempleShape shape,
        (int X, int Z) aim)
    {
        _land = land;
        _random = new SplitMix64(hash);
        _bounds = bounds;
        _gate = gate;
        _shape = shape;
        _aim = aim;
    }

    /// <summary>Whether there is rock for the treasure room behind the lower shrine at all.</summary>
    internal static bool HasRoomBehind(ShrineLand land, in ShrineFrame door)
    {
        for (var length = MinDoorRun; length <= MaxDoorRun; length += 2)
        {
            var (run, room) = Lay(new ShrinePiece(ShrinePart.Passage, door.X, door.Y, door.Z, door.DX, door.DZ, length), ShrinePart.Treasure, 4);
            if (land.Holds(run) && land.Holds(room)) return true;
        }
        return false;
    }

    /// <summary>Tries for one way up from the lower shrine's back door (<paramref name="door"/>, its v running into the rock).</summary>
    internal bool TryClimb(in ShrineFrame door)
    {
        for (var length = MinDoorRun; length <= MaxDoorRun && Pieces.Count == 0; length += 2)
            TryAdd(Run(door.X, door.Y, door.Z, door.DX, door.DZ, length, 0), ShrinePart.Treasure, 4);
        if (Pieces.Count == 0) return false;
        for (var length = MinDoorRun; length <= MaxDoorRun && Pieces.Count == 2; length += 2)
            foreach (var (dx, dz) in Exits())
                if (TryLeave(dx, dz, length, 0, ShrinePart.Puzzle, 5)) break;
        if (Pieces.Count == 2) return false;

        var rooms = Rooms();
        var start = Pieces[^1].Y;
        var goal = _land.GroundAt(Pieces[^1].X, Pieces[^1].Z) + 1 + _shape.Rise;
        for (var tries = 0; tries < MaxTries; tries++)
        {
            var room = Pieces[^1];
            var placed = Pieces.FindAll(piece => piece.Part is ShrinePart.Darts or ShrinePart.Spikes or ShrinePart.Nest).Count;
            var left = _land.GroundAt(room.X, room.Z) + 1 + _shape.Rise - room.Y;
            if (placed == rooms.Length && left < JungleShrineConfig.MaxLastRun && TryRise()) return true;
            var due = placed < rooms.Length && room.Y - start >= (goal - start) * (placed + 0.6f) / (rooms.Length + 0.8f);
            if (left >= _shape.Rise + 8 && Pieces.Count < 2 * MaxFlights && TryFlight(left, due ? rooms[placed] : ShrinePart.Landing))
                continue;
            // Stuck: a few flights back and another way from there
            var back = Math.Min(1 + _random.NextInt(3), Pieces.Count / 2 - 2);
            if (back == 0) return false;
            Pieces.RemoveRange(Pieces.Count - 2 * back, 2 * back);
        }
        return false;
    }

    // What the rooms above the puzzle are, from the puzzle up: always darts and spikes, in most a nest as well
    private ShrinePart[] Rooms()
    {
        var (one, other) = _random.NextInt(2) == 0 ? (ShrinePart.Darts, ShrinePart.Spikes) : (ShrinePart.Spikes, ShrinePart.Darts);
        return _random.NextInt(4) == 0 ? [one, other] : [one, ShrinePart.Nest, other];
    }

    // One flight on to a landing or a room, turning wherever there is place
    private bool TryFlight(int left, ShrinePart part)
    {
        var size = part == ShrinePart.Landing ? 1 : 4;
        foreach (var (dx, dz) in Exits())
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var length = _random.NextInt(JungleShrineConfig.MinRun, JungleShrineConfig.MaxRun + 1);
            // Never so high that the next flight could not come up under the shrine
            var rise = Math.Min(length - 2 - _random.NextInt(3), left - _shape.Rise - 11);
            if (rise < 0) rise = 0;
            if (TryLeave(dx, dz, length, rise, part, size)) return true;
        }
        return false;
    }

    // The three ways out of the last room: those that lead nearer to the aim first, in any order when it is near
    private (int X, int Z)[] Exits()
    {
        var room = Pieces[^1];
        (int X, int Z) ahead = (-room.InX, -room.InZ), right = (-ahead.Z, ahead.X), left = (ahead.Z, -ahead.X);
        // A corner turns; only now and then does the way run straight on
        if (_random.NextInt(2) == 0) (right, left) = (left, right);
        (int X, int Z)[] exits = _random.NextInt(4) == 0 ? [ahead, right, left] : [right, left, ahead];
        int toX = _aim.X - room.X, toZ = _aim.Z - room.Z;
        if (Math.Max(Math.Abs(toX), Math.Abs(toZ)) > AimNear && _random.NextInt(5) > 0)
            Array.Sort(exits, (a, b) => (b.X * toX + b.Z * toZ).CompareTo(a.X * toX + a.Z * toZ));
        return exits;
    }

    private bool TryLeave(int dx, int dz, int length, int rise, ShrinePart part, int size)
    {
        var room = Pieces[^1];
        var reach = room.Size + 1;
        if (!TryAdd(Run(room.X + dx * reach, room.Y, room.Z + dz * reach, dx, dz, length, rise), part, size)) return false;
        Pieces[^3] = room with { DX = dx, DZ = dz };
        return true;
    }

    private ShrinePiece Run(int x, int y, int z, int dx, int dz, int length, int rise) =>
        new(ShrinePart.Passage, x, y, z, dx, dz, length, rise, rise == 0 ? 0 : 1 + _random.NextInt(length - rise));

    private static (ShrinePiece Run, ShrinePiece Room) Lay(in ShrinePiece run, ShrinePart part, int size)
    {
        var (x, z) = run.End;
        return (run, new ShrinePiece(part, x + run.DX * (size + 1), run.Y + run.Rise, z + run.DZ * (size + 1),
            run.DX, run.DZ, size, InX: -run.DX, InZ: -run.DZ));
    }

    // A run and the room at its end, when both have their place
    private bool TryAdd(in ShrinePiece run, ShrinePart part, int size)
    {
        var (_, room) = Lay(run, part, size);
        if (!IsFree(run.Box, 1) || !IsFree(room.Box, 0) || !_land.Holds(run) || !_land.Holds(room)) return false;
        Pieces.Add(run);
        Pieces.Add(room);
        return true;
    }

    // Whether a box is inside the shrine's own land and clear of the pieces laid so far but the last few
    private bool IsFree(in ShrineBox box, int but)
    {
        if (box.MinX < _bounds.MinX || box.MaxX > _bounds.MaxX || box.MinZ < _bounds.MinZ || box.MaxZ > _bounds.MaxZ) return false;
        if (Pieces.Count > 0 && box.Meets(_gate)) return false;
        for (var i = 0; i < Pieces.Count - but; i++)
        {
            // A corner's two runs touch wall to wall
            if (but > 0 && i == Pieces.Count - but - 1) continue;
            if (box.Meets(Pieces[i].Box)) return false;
        }
        return true;
    }

    // The last flight, up into the shrine
    private bool TryRise()
    {
        var room = Pieces[^1];
        foreach (var (dx, dz) in Exits())
        for (var length = 11; length <= JungleShrineConfig.MaxLastRun; length++)
        {
            int x = room.X + dx * (room.Size + 1), z = room.Z + dz * (room.Size + 1);
            var end = new ShrineFrame(x + dx * (length - 1), 0, z + dz * (length - 1), dx, dz);
            var floor = _land.GroundAt(end.X, end.Z) + 1 + _shape.Rise;
            // The stairs reach the top just before the last column, after a few level ones at most
            var lead = length - 1 - (floor - room.Y);
            if (lead is < -JungleShrineConfig.MaxGroundSpread or > 10) continue;
            if (!ShrineTemple.TryLevel(_land, _shape, end, out var ground)) continue;
            floor = ground + 1 + _shape.Rise;
            var rise = floor - room.Y;
            lead = length - 1 - rise;
            if (lead is < 1 or > 8 || rise < ShrineTempleShape.ChamberFront - ShrineTempleShape.ChamberBack) continue;
            var run = new ShrinePiece(ShrinePart.Passage, x, room.Y, z, dx, dz, length, rise, lead);
            var temple = end with { Y = floor };
            var body = ShrineTemple.Bounds(_shape, temple);
            if (!IsFree(run.Box, 1) || !_land.Holds(run, bare: 1 - _shape.Back) || !IsClear(body)) continue;
            Pieces[^1] = room with { DX = dx, DZ = dz };
            Pieces.Add(run);
            Temple = temple;
            return true;
        }
        return false;
    }

    private bool IsClear(in ShrineBox body)
    {
        // The ground eased round it is the cell's own as well
        const int eased = JungleShrineConfig.GroundBlend + 2;
        if (body.MinX - eased < _bounds.MinX || body.MaxX + eased > _bounds.MaxX || body.MinZ - eased < _bounds.MinZ
            || body.MaxZ + eased > _bounds.MaxZ) return false;
        foreach (var piece in Pieces)
            if (body.Meets(piece.Box)) return false;
        return true;
    }
}
