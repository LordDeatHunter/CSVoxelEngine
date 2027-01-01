using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// The puzzle of the watching statues: three or four stand near a room's corners and stare in different directions, and
/// where their gazes cross lies a stone button (<see cref="Button"/>). Others just like it lie round the floor
/// (<see cref="Decoys"/>), with tufts of grass between them (<see cref="Tufts"/>).
/// The heads are turned so that every gaze meets the button exactly, passes no other statue, and crosses at least one
/// other at a clear angle; no decoy, and no cell of the room but the ones right beside the button, lies within
/// <see cref="ClearOfGazes"/> of all of them. A pure function of the room and a hash, with no state of its own:
/// <see cref="Puzzles.WatchedButton"/> stands them in a room with the buttons and the tufts. The statues and the button are
/// drawn before the decoys and from a stream of their own, so they stand where worlds saved without decoys have them.
/// </summary>
public sealed class WatchingStatues
{
    /// <summary>How far every cell but the button's neighbors, a decoy's above all, keeps from at least one gaze, in
    /// blocks.</summary>
    public const float ClearOfGazes = 1.5f;

    /// <summary>The least angle two of the gazes cross at over the floor, radians.</summary>
    public const float ClearAngle = 50f * MathF.PI / 180f;

    /// <summary>The height over the floor the statues look at: the button's plate, under its knob.</summary>
    public const float ButtonHeight = 1f / 16f;

    // Nearer than this a statue would have to bend its neck too far down
    private const float NearestStatue = 2.2f;
    // How far a gaze passes a statue that is not its own, over the floor
    private const float ClearOfStatues = 0.9f;
    // The least distance between two statues of a cramped room, and how often it is tried
    private const float StatuesApart = 2f;
    private const int CrampedTries = 200;
    // The share of the open floor that grows a tuft, and the columns one keeps from a button
    private const float TuftShare = 0.2f;
    private const int TuftGap = 2;

    /// <summary>The fewest decoys a room is laid with.</summary>
    public const int LeastDecoys = 2;

    // The decoys a room gets where it has the space, one more for so many columns of open floor
    private const int UsualDecoys = 3;
    private const int MostDecoys = 5;
    private const int ColumnsPerDecoy = 16;
    // The columns from one button to the next, the wider the better, and how many ways to spread them are tried
    private const int WidestGap = 4;
    private const int NarrowestGap = 2;
    private const int SpreadTries = 12;
    private const ulong DecoySalt = 0x4445434FUL;

    private WatchingStatues(IReadOnlyList<GardenStatueSpot> statues, (int U, int Y, int V) button,
        IReadOnlyList<(int U, int Y, int V)> decoys, IReadOnlyList<(int U, int Y, int V)> tufts)
    {
        Statues = statues;
        Button = button;
        Decoys = decoys;
        Tufts = tufts;
    }

    /// <summary>The statues, looking at the button.</summary>
    public IReadOnlyList<GardenStatueSpot> Statues { get; }

    /// <summary>The local cell of the button they look at, on the floor.</summary>
    public (int U, int Y, int V) Button { get; }

    /// <summary>The local cells of the buttons that only look like it.</summary>
    public IReadOnlyList<(int U, int Y, int V)> Decoys { get; }

    /// <summary>The local cells of the tufts.</summary>
    public IReadOnlyList<(int U, int Y, int V)> Tufts { get; }

    /// <summary>Lays the puzzle out in <paramref name="room"/>, or null when it is too cramped for its statues (a few
    /// nine by nine rooms of four doorways and more).</summary>
    public static WatchingStatues? Lay(GardenLayout layout, GardenSpace room, ulong hash)
    {
        var rng = new SplitMix64(hash);
        var corners = Corners(layout, room);
        var floor = OpenFloor(layout, room, room.FreeArea.Grown(-1), rng);
        // All four where the room is wide enough for them, else three: whichever corner is left out first
        var skip = rng.NextInt(corners.Length);
        var decoyRng = new SplitMix64(SplitMix64.Mix(hash ^ DecoySalt));
        if (rng.NextInt(2) == 0 && TryAim(room, corners, floor) is { } four)
            return Finish(layout, room, corners, four, floor, rng, decoyRng);
        for (var i = 0; i < corners.Length; i++)
        {
            var left = (skip + i) % corners.Length;
            var three = corners.Where((_, c) => c != left).ToArray();
            if (TryAim(room, three, floor) is { } button)
                return Finish(layout, room, three, button, floor, rng, decoyRng);
        }
        return LayCramped(layout, room, rng, decoyRng);
    }

    // A small room whose doorways take its corners: three statues wherever they fit, the button up to the free area's edge
    private static WatchingStatues? LayCramped(GardenLayout layout, GardenSpace room, SplitMix64 rng, SplitMix64 decoyRng)
    {
        var floor = OpenFloor(layout, room, room.FreeArea, rng);
        var stands = floor.Where(cell => !GardenDressing.IsDoorLane(layout, room, cell.U, cell.V, margin: 1)).ToArray();
        if (stands.Length == 0) return null;
        for (var i = 0; i < CrampedTries; i++)
        {
            (int U, int V)[] three = [Any(), Any(), Any()];
            if (IsApart(three[0], three[1]) && IsApart(three[1], three[2]) && IsApart(three[0], three[2])
                && TryAim(room, three, floor) is { } button)
                return Finish(layout, room, three, button, floor, rng, decoyRng);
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

    // Null where too few decoys find a place
    private static WatchingStatues? Finish(GardenLayout layout, GardenSpace room, (int U, int V)[] columns, (int U, int V) button,
        (int U, int V)[] floor, SplitMix64 rng, SplitMix64 decoyRng)
    {
        var y = room.FloorY + 1;
        var target = TargetIn(room, button);
        var eyes = EyesOn(room, columns, target);
        var statues = Array.ConvertAll(columns, column => Watching(column, y, target, rng));
        var tufts = floor.Where(cell => rng.NextFloat() < TuftShare && !columns.Contains(cell)
                                        && cell != button && IsClearOfAGaze(new Vector3(cell.U, y, cell.V), eyes, target)).ToArray();
        var decoys = DecoysOf(layout, room, columns, button, cell => IsClearOfAGaze(new Vector3(cell.U, y, cell.V), eyes, target), decoyRng);
        if (decoys.Count < LeastDecoys) return null;
        return new WatchingStatues(statues, (button.U, y, button.V), [.. decoys.Select(cell => (cell.U, y, cell.V))],
            [.. tufts.Where(t => Gap(t, button) >= TuftGap && decoys.TrueForAll(d => Gap(t, d) >= TuftGap)).Select(cell => (cell.U, y, cell.V))]);
    }

    // The decoys of the room, on the best floor that holds enough of them. The last, the whole floor but a walk along the
    // walls, always does, so that no room the statues fit is lost to them: that would deal the puzzles of saved gardens anew
    private static List<(int U, int V)> DecoysOf(GardenLayout layout, GardenSpace room, (int U, int V)[] statues,
        (int U, int V) button, Func<(int U, int V), bool> isTold, SplitMix64 rng)
    {
        var wanted = Math.Clamp(room.FreeArea.Width * room.FreeArea.Depth / ColumnsPerDecoy, UsualDecoys, MostDecoys);
        var wide = room.Box.Grown(-1);
        List<(int U, int V)> decoys = [];
        foreach (var (area, fromStatue, inLanes) in new[] { (room.FreeArea, NearestStatue, false), (wide, 1.5f, false), (wide, 1f, true) })
        {
            decoys = Spread(DecoyFloor(layout, room, statues, area, fromStatue, inLanes).Where(isTold).ToArray(), button, wanted, rng);
            if (decoys.Count >= LeastDecoys) break;
        }
        return decoys;
    }

    // The columns of an area a decoy may lie in: not in the room's middle, over which its key may float, nor on the way to a
    // hidden hole, so far from every statue, and out of the doorways' lanes unless they are allowed too
    private static IEnumerable<(int U, int V)> DecoyFloor(GardenLayout layout, GardenSpace room, (int U, int V)[] statues,
        GardenBox area, float fromStatue, bool inLanes)
    {
        var (box, nook) = (room.Box, layout.NookOf(room.Index));
        for (var u = area.U0; u <= area.U1; u++)
        for (var v = area.V0; v <= area.V1; v++)
        {
            var isMiddle = u == box.CenterU && (v == box.CenterV || v == box.CenterV + 1);
            if (isMiddle || nook?.IsBeforePatch(u, v) == true) continue;
            if (!inLanes && GardenDressing.IsDoorLane(layout, room, u, v, margin: 0)) continue;
            var at = new Vector2(u, v);
            if (Array.TrueForAll(statues, s => Vector2.Distance(at, Point(s)) >= fromStatue)) yield return (u, v);
        }
    }

    // Up to so many of the columns as far from each other and from the button as leaves the usual number of them
    private static List<(int U, int V)> Spread((int U, int V)[] stands, (int U, int V) button, int wanted, SplitMix64 rng)
    {
        List<(int U, int V)> best = [];
        for (var gap = WidestGap; gap >= NarrowestGap && best.Count < UsualDecoys; gap--)
        for (var i = 0; i < SpreadTries && best.Count < wanted; i++)
        {
            Puzzles.GardenRoomSketch.Shuffle(stands, rng);
            var picked = new List<(int U, int V)>(wanted);
            foreach (var cell in stands)
                if (picked.Count < wanted && Gap(cell, button) >= gap && picked.TrueForAll(p => Gap(cell, p) >= gap)) picked.Add(cell);
            if (picked.Count > best.Count) best = picked;
        }
        return best;
    }

    private static int Gap((int U, int V) a, (int U, int V) b) => Math.Max(Math.Abs(a.U - b.U), Math.Abs(a.V - b.V));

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
