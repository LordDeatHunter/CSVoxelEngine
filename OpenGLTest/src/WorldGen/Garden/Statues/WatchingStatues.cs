using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// The puzzle of the watching statues: three or four stand near a room's corners and stare in different directions, and
/// where their gazes cross, one tuft of grass hides a stone button (<see cref="Button"/>, the block
/// <c>garden_button_hidden</c>). Tufts that hide nothing (<see cref="Tufts"/>, <c>garden_tuft</c>) grow round the floor.
/// The heads are turned so that every gaze meets the button exactly, passes no other statue, and crosses at least one
/// other at a clear angle; no tuft but its own, and no cell of the room but the ones right beside it, lies within
/// <see cref="ClearOfGazes"/> of all of them. A pure function of the room and a hash, with no state of its own: whoever
/// runs the room adds <see cref="Statues"/> to the garden's plan, sets the button and the tufts, and finishes the room
/// when a player uses the cell <see cref="IsButton"/> names.
/// </summary>
public sealed class WatchingStatues
{
    /// <summary>How far every cell but the button's neighbors, and every tuft that hides nothing, keeps from at least one
    /// gaze, in blocks.</summary>
    public const float ClearOfGazes = 1.5f;

    /// <summary>The least angle two of the gazes cross at over the floor, radians.</summary>
    public const float ClearAngle = 50f * MathF.PI / 180f;

    /// <summary>The button's top over the floor, the height the statues look at.</summary>
    public const float ButtonHeight = 1f / 16f;

    // Nearer than this a statue would have to bend its neck too far down
    private const float NearestStatue = 2.2f;
    // How far a gaze passes a statue that is not its own, over the floor
    private const float ClearOfStatues = 0.9f;
    // The least distance between two statues of a cramped room, and how often it is tried
    private const float StatuesApart = 2f;
    private const int CrampedTries = 200;
    // The share of the open floor that grows a tuft
    private const float TuftShare = 0.2f;

    private WatchingStatues(IReadOnlyList<GardenStatueSpot> statues, (int U, int Y, int V) button,
        IReadOnlyList<(int U, int Y, int V)> tufts)
    {
        Statues = statues;
        Button = button;
        Tufts = tufts;
    }

    /// <summary>The statues, looking at the button.</summary>
    public IReadOnlyList<GardenStatueSpot> Statues { get; }

    /// <summary>The local cell the button hides in, on the floor.</summary>
    public (int U, int Y, int V) Button { get; }

    /// <summary>The local cells of the tufts that hide nothing.</summary>
    public IReadOnlyList<(int U, int Y, int V)> Tufts { get; }

    /// <summary>Whether using this local cell presses the button, which solves the room.</summary>
    public bool IsButton(int u, int y, int v) => (u, y, v) == Button;

    /// <summary>Lays the puzzle out in <paramref name="room"/>, or null when it is too cramped for it (a few nine by
    /// nine rooms of four doorways and more).</summary>
    public static WatchingStatues? Lay(GardenLayout layout, GardenSpace room, ulong hash)
    {
        var rng = new SplitMix64(hash);
        var corners = Corners(layout, room);
        var floor = OpenFloor(layout, room, room.FreeArea.Grown(-1), rng);
        // All four where the room is wide enough for them, else three: whichever corner is left out first
        var skip = rng.NextInt(corners.Length);
        if (rng.NextInt(2) == 0 && TryAim(room, corners, floor) is { } four) return Finish(room, corners, four, floor, rng);
        for (var i = 0; i < corners.Length; i++)
        {
            var left = (skip + i) % corners.Length;
            var three = corners.Where((_, c) => c != left).ToArray();
            if (TryAim(room, three, floor) is { } button) return Finish(room, three, button, floor, rng);
        }
        return LayCramped(layout, room, rng);
    }

    // A small room whose doorways take its corners: three statues wherever they fit, the button up to the free area's edge
    private static WatchingStatues? LayCramped(GardenLayout layout, GardenSpace room, SplitMix64 rng)
    {
        var floor = OpenFloor(layout, room, room.FreeArea, rng);
        var stands = floor.Where(cell => !GardenDressing.IsDoorLane(layout, room, cell.U, cell.V, margin: 1)).ToArray();
        if (stands.Length == 0) return null;
        for (var i = 0; i < CrampedTries; i++)
        {
            (int U, int V)[] three = [Any(), Any(), Any()];
            if (IsApart(three[0], three[1]) && IsApart(three[1], three[2]) && IsApart(three[0], three[2])
                && TryAim(room, three, floor) is { } button)
                return Finish(room, three, button, floor, rng);
        }
        return null;

        (int U, int V) Any() => stands[rng.NextInt(stands.Length)];
    }

    private static bool IsApart((int U, int V) a, (int U, int V) b) => Vector2.Distance(Point(a), Point(b)) >= StatuesApart;

    // The free cell nearest each corner of the free area that no doorway's lane crosses
    private static (int U, int V)[] Corners(GardenLayout layout, GardenSpace room)
    {
        var area = room.FreeArea;
        ReadOnlySpan<(int U, int V)> ends = [(area.U0, area.V0), (area.U1, area.V0), (area.U1, area.V1), (area.U0, area.V1)];
        var corners = new (int U, int V)[ends.Length];
        for (var i = 0; i < ends.Length; i++)
        {
            var best = int.MaxValue;
            for (var u = area.U0; u <= area.U1; u++)
            for (var v = area.V0; v <= area.V1; v++)
            {
                var distance = Math.Abs(u - ends[i].U) + Math.Abs(v - ends[i].V);
                if (distance >= best || GardenDressing.IsDoorLane(layout, room, u, v, margin: 1)) continue;
                best = distance;
                corners[i] = (u, v);
            }
        }
        return corners;
    }

    // The cells of an area a tuft may grow in, out of every doorway's lane, in a hashed order
    private static (int U, int V)[] OpenFloor(GardenLayout layout, GardenSpace room, GardenBox area, SplitMix64 rng)
    {
        var cells = new List<(int U, int V)>();
        for (var u = area.U0; u <= area.U1; u++)
        for (var v = area.V0; v <= area.V1; v++)
            if (!GardenDressing.IsDoorLane(layout, room, u, v, margin: 0))
                cells.Insert(rng.NextInt(cells.Count + 1), (u, v));
        return [.. cells];
    }

    // The first cell of the floor every one of the statues can look at past the others, with two gazes crossing clearly
    private static (int U, int V)? TryAim(GardenSpace room, (int U, int V)[] statues, (int U, int V)[] floor)
    {
        // Two corners of a crowded room may come to the same cell
        if (statues.Distinct().Count() < statues.Length) return null;
        foreach (var cell in floor)
        {
            var at = new Vector2(cell.U, cell.V);
            if (statues.Any(s => Vector2.Distance(at, Point(s)) < NearestStatue)) continue;
            if (statues.Any(s => statues.Any(o => o != s && DistanceToPath(Point(o), Point(s), at) < ClearOfStatues))) continue;
            if (statues.Any(s => statues.Any(o => CrossesClearly(at - Point(s), at - Point(o)))) && IsUnmistakable(room, statues, cell))
                return cell;
        }
        return null;
    }

    // Whether no cell two or more from this one lies near all of the gazes on it
    private static bool IsUnmistakable(GardenSpace room, (int U, int V)[] statues, (int U, int V) cell)
    {
        var target = TargetIn(room, cell);
        var eyes = EyesOn(room, statues, target);
        var box = room.Box;
        for (var u = box.U0; u <= box.U1; u++)
        for (var v = box.V0; v <= box.V1; v++)
            if (Math.Max(Math.Abs(u - cell.U), Math.Abs(v - cell.V)) >= 2
                && !IsClearOfAGaze(new Vector3(u, room.FloorY + 1, v), eyes, target)) return false;
        return true;
    }

    // What the statues look at: the top of the button in the cell
    private static Vector3 TargetIn(GardenSpace room, (int U, int V) cell) => new(cell.U, room.FloorY + 1 + ButtonHeight, cell.V);

    // Where the eyes of statues in these columns are while they look at the target
    private static Vector3[] EyesOn(GardenSpace room, (int U, int V)[] statues, Vector3 target) => Array.ConvertAll(statues, column =>
    {
        var floor = new Vector3(column.U, room.FloorY + 1, column.V);
        var (yaw, pitch) = StatueBody.LookAt(floor, 0f, target);
        return StatueBody.Gaze(floor, 0f, yaw, pitch).Origin;
    });

    private static Vector2 Point((int U, int V) column) => new(column.U, column.V);

    // Whether two ways over the floor meet at a clear angle, neither nearly along the other nor nearly against it
    private static bool CrossesClearly(Vector2 a, Vector2 b) =>
        MathF.Abs(Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b))) <= MathF.Cos(ClearAngle);

    private static float DistanceToPath(Vector2 point, Vector2 from, Vector2 to)
    {
        var way = to - from;
        var along = MathUtils.Clamp01(Vector2.Dot(point - from, way) / way.LengthSquared());
        return Vector2.Distance(point, from + way * along);
    }

    private static WatchingStatues Finish(GardenSpace room, (int U, int V)[] columns, (int U, int V) button,
        (int U, int V)[] floor, SplitMix64 rng)
    {
        var y = room.FloorY + 1;
        var target = TargetIn(room, button);
        var eyes = EyesOn(room, columns, target);
        var statues = Array.ConvertAll(columns, column => Watching(column, y, target, rng));
        var tufts = floor.Where(cell => rng.NextFloat() < TuftShare && !columns.Contains(cell)
                                        && cell != button && IsClearOfAGaze(new Vector3(cell.U, y, cell.V), eyes, target))
            .Select(cell => (cell.U, y, cell.V)).ToArray();
        return new WatchingStatues(statues, (button.U, y, button.V), tufts);
    }

    // A statue whose body stands square to the room, whichever of the ways its neck allows, and whose head does the looking
    private static GardenStatueSpot Watching((int U, int V) column, int y, Vector3 target, SplitMix64 rng)
    {
        var floor = new Vector3(column.U, y, column.V);
        var turn = rng.NextInt(4);
        for (var i = 0; i < 4; i++)
        {
            var yaw = StatueBody.Wrap(((turn + i) & 3) * MathF.PI * 0.5f);
            var (headYaw, headPitch) = StatueBody.LookAt(floor, yaw, target);
            if (StatueBody.CanTurn(headYaw, headPitch)) return new GardenStatueSpot(column.U, column.V, y, yaw, headYaw, headPitch);
        }
        throw new InvalidOperationException($"No statue at {column} can look at {target}.");
    }

    // Whether the point keeps its distance from at least one of the gazes, eye to target
    private static bool IsClearOfAGaze(Vector3 point, Vector3[] eyes, Vector3 target)
    {
        foreach (var eye in eyes)
        {
            var way = target - eye;
            var along = MathUtils.Clamp01(Vector3.Dot(point - eye, way) / way.LengthSquared());
            if (Vector3.Distance(point, eye + way * along) > ClearOfGazes) return true;
        }
        return false;
    }
}
