using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.VisualTest;

/// <summary>
/// A scenario's <c>garden</c> step, a place in the Lost Garden nearest the camera, and its <c>gardenplay</c> step, what
/// players do to its gates; both found from its layout, so a scenario films a kind of room or gate without knowing where the
/// seed put one. GL-free.
/// </summary>
internal static class ScenarioGarden
{
    /// <summary>What the step's <c>at</c> may name: three views from outside, a space of a floor or a room of one purpose, a
    /// gate or one of a kind, a statue, or a puzzle's room, one of its pieces or its mural.</summary>
    internal static readonly string[] Places =
    [
        "air", "hill", "mouth", "entrance", "hub", "hall", "room", "stair", "gate", "approach", "bosshall", "treasury",
        "keyroom", "puzzleroom", "fightroom", "restroom", "keygate", "puzzlegate", "fightgate", "symbolgate",
        "statue", "puzzle", "piece", "hint",
    ];

    /// <summary>What the step's <c>kind</c> may name: a kind of puzzle.</summary>
    internal static readonly string[] Puzzles = Array.ConvertAll(GardenPuzzleKinds.All, k => k.Name);

    /// <summary>What a <c>gardenplay</c> step may do: finish the room at a place (or the rooms that open the gate there),
    /// put a waiting key on the floor's ring, or click a gate.</summary>
    internal static readonly string[] Plays = ["finish", "key", "click"];

    /// <summary>The eye and the look, in degrees, of the place: a view of the hill from the open air, or a stand in the
    /// <paramref name="index"/>th space (or before the gate) of that kind on <paramref name="floor"/>, looking across
    /// it. For the first puzzle of <paramref name="kind"/> (any without one) on the floor, or on either with floor 0: its
    /// room, a stand before its <paramref name="index"/>th piece in the order that solves it, or before its
    /// mural.</summary>
    internal static (Vector3 Eye, float Yaw, float Pitch) Stand(Vector3 from, string place, int floor, int index, string? kind)
    {
        var site = Nearest(from);
        return place switch
        {
            "air" => Look(site, (-110, 55), site.BaseY + 50, (0, 0), site.BaseY + 30),
            "hill" => Look(site, (-85, -45), site.BaseY + 14, (-20, 0), site.BaseY + 16),
            "mouth" => Look(site, (GardenMouth.FaceU - 14, 0), site.BaseY + 3, (GardenMouth.FaceU, 0), site.BaseY + 4),
            "statue" => BeforeStatue(site, floor, index),
            "puzzle" => Across(site, PuzzleOf(site, kind, floor).Room),
            "piece" => BeforePiece(site, PuzzleOf(site, kind, floor), index),
            "hint" => BeforeHint(site, PuzzleOf(site, kind, floor)),
            _ when place.EndsWith("gate", StringComparison.Ordinal) => BeforeGate(site, FindGate(site, place, floor, index)),
            _ => InSpace(site, FindSpace(site, place, floor, index)),
        };
    }

    /// <summary>Does to the nearest garden what a <c>gardenplay</c> step names, on the side that runs the world.</summary>
    internal static void Play(World world, string play, string place, int floor, int index)
    {
        if (world.Gardens.Scenes == null) throw new InvalidOperationException("The gardenplay step needs the side that runs the world.");
        var site = Nearest(world.Camera.Position);
        var record = world.Gardens.Track(site);
        switch (play)
        {
            case "key":
                var giver = site.Layout.Spaces.FirstOrDefault(s => s.Floor == floor && record.Progress.IsKeyWaiting(s.Index))
                            ?? throw new InvalidOperationException($"The gardenplay step found no key waiting on floor {floor}.");
                world.Gardens.TakeKey(record, giver.Index);
                break;
            case "click":
                var (u, y, v) = FindGate(site, place, floor, index).GateCells.ElementAt(MiddleCell);
                var (x, z) = site.ToWorld(u, v);
                world.Gardens.UseGate(x, y, z);
                break;
            default:
                Finish(site, record.Progress, place, floor, index);
                break;
        }
    }

    // The center of a gate's nine cells
    private const int MiddleCell = 4;

    private static void Finish(GardenSite site, GardenProgress progress, string place, int floor, int index)
    {
        if (!place.EndsWith("gate", StringComparison.Ordinal))
        {
            progress.FinishRoom(FindSpace(site, place, floor, index).Index);
            return;
        }
        var gate = FindGate(site, place, floor, index);
        if (gate.Kind != GardenGateKind.Symbol)
        {
            progress.FinishRoom(gate.A);
            return;
        }
        var on = site.Layout.Spaces[gate.A].Floor;
        foreach (var room in site.Layout.Spaces.Where(s => s.Floor == on)) progress.FinishRoom(room.Index);
    }

    private static GardenSite Nearest(Vector3 from) =>
        GardenPlacement.TryFindNearest((int)MathF.Floor(from.X), (int)MathF.Floor(from.Z), GardenConfig.LocateRings, out var site)
            ? site
            : throw new InvalidOperationException("The scenario found no Lost Garden near the camera.");

    // The index-th space of the kind, or room of the purpose, the place names; floor 0 for any floor
    private static GardenSpace FindSpace(GardenSite site, string place, int floor, int index)
    {
        var spaces = site.Layout.Spaces.Where(s => floor == 0 || s.Floor == floor);
        var purpose = place switch
        {
            "keyroom" => GardenRoomPurpose.Key,
            "puzzleroom" => GardenRoomPurpose.Puzzle,
            "fightroom" => GardenRoomPurpose.Fight,
            "restroom" => GardenRoomPurpose.Rest,
            _ => GardenRoomPurpose.None,
        };
        spaces = purpose != GardenRoomPurpose.None
            ? spaces.Where(s => s.Purpose == purpose)
            : spaces.Where(s => s.Kind == Enum.Parse<GardenSpaceKind>(place, ignoreCase: true));
        return spaces.ElementAtOrDefault(index)
               ?? throw new InvalidOperationException($"The scenario found no {place} {index} on floor {floor}.");
    }

    // The index-th gate, of the kind the place names if it names one; floor 0 for any floor
    private static GardenLink FindGate(GardenSite site, string place, int floor, int index)
    {
        var layout = site.Layout;
        var gates = layout.Links.Where(l => l.Kind != GardenGateKind.Open && (floor == 0 || layout.Spaces[l.A].Floor == floor));
        if (place != "gate")
        {
            var kind = Enum.Parse<GardenGateKind>(place[..^"gate".Length], ignoreCase: true);
            gates = gates.Where(l => l.Kind == kind);
        }
        return gates.ElementAtOrDefault(index)
               ?? throw new InvalidOperationException($"The scenario found no {place} {index} on floor {floor}.");
    }

    // From one corner of the open floor to the other, where a stair's shaft is seen from its upper landing
    private static (Vector3 Eye, float Yaw, float Pitch) InSpace(GardenSite site, GardenSpace space)
    {
        if (space.Kind == GardenSpaceKind.Stair)
        {
            var way = site.Layout.Links.First(l => l.B == space.Index);
            return Look(site, way.ColumnAt(GardenConfig.ShellBlocks, 0), way.FloorY + 1, (space.Box.CenterU, space.Box.V1),
                way.FloorY - 3);
        }
        return Across(site, space);
    }

    private static (Vector3 Eye, float Yaw, float Pitch) Across(GardenSite site, GardenSpace space)
    {
        var area = space.FreeArea;
        return Look(site, (area.U0, area.V0), space.FloorY + 1, (area.U1, area.V1), space.FloorY + 2);
    }

    // Three blocks before the statue, looking into its face
    private static (Vector3 Eye, float Yaw, float Pitch) BeforeStatue(GardenSite site, int floor, int index)
    {
        var spot = site.Statues.Spots.Where(s => site.Layout.Spaces.Any(space => space.Floor == floor && space.Holds(s.U, s.Y, s.V)))
                       .ElementAtOrDefault(index)
                   ?? throw new InvalidOperationException($"The garden step found no statue {index} on floor {floor}.");
        var front = StatueBody.Forward(spot.Yaw, 0f) * 3f;
        return Look(site, (spot.U + (int)MathF.Round(front.X), spot.V + (int)MathF.Round(front.Z)), spot.Y, (spot.U, spot.V), spot.Y + 1);
    }

    private static GardenPuzzleRoom PuzzleOf(GardenSite site, string? kind, int floor) =>
        site.Furniture.Puzzles.FirstOrDefault(p => (kind == null || p.Kind.Name == kind) && (floor == 0 || p.Room.Floor == floor))
        ?? throw new InvalidOperationException($"The garden step found no puzzle {kind} on floor {floor}.");

    // Two blocks before the piece, on the side of the middle of the place it is in, looking at its top cell. The flowers go
    // in the order of their mural, a hidden wall's one piece is seen from before its patch and a waterfall's water from
    // before the pool's rim
    private static (Vector3 Eye, float Yaw, float Pitch) BeforePiece(GardenSite site, GardenPuzzleRoom puzzle, int index)
    {
        if (puzzle.Kind is Waterfall && index == Waterfall.WaterPiece) return BeforePool(site, puzzle);
        var room = puzzle.Room;
        if (puzzle.Kind.FillsNook)
        {
            var nook = puzzle.Nook!;
            return Look(site, nook.Wall.ColumnAt(-2, nook.PatchAt), nook.FloorY + 1, nook.Wall.ColumnAt(0, nook.PatchAt),
                nook.FloorY + GardenNook.PatchRows);
        }
        var piece = puzzle.Kind is FlowerSequence ? puzzle.Answer[index] : index;
        var at = puzzle.Pieces[piece][^1];
        var around = site.Layout.Spaces.FirstOrDefault(s => s.Holds(at.U, at.Y, at.V)) ?? room;
        int du = around.Box.CenterU - at.U, dv = around.Box.CenterV - at.V;
        var stand = Math.Abs(du) > Math.Abs(dv) ? (at.U + 2 * Math.Sign(du), at.V) : (at.U, at.V + 2 * Math.Sign(dv));
        return Look(site, stand, room.FloorY + 1, (at.U, at.V), at.Y);
    }

    // The key comes up beside the rim's front, the one side of that cell without water
    private static (Vector3 Eye, float Yaw, float Pitch) BeforePool(GardenSite site, GardenPuzzleRoom puzzle)
    {
        var water = puzzle.Pieces[Waterfall.WaterPiece];
        var at = puzzle.KeyOver!.Value;
        var (du, dv) = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.First(way =>
            Array.IndexOf(water, new GardenCell(at.U + way.Item1, at.Y, at.V + way.Item2)) < 0);
        return Look(site, (at.U + 2 * du, at.V + 2 * dv), puzzle.Room.FloorY + 1, (at.U, at.V), at.Y);
    }

    // Before the middle of the mural: in its nook, or four blocks back in the space
    private static (Vector3 Eye, float Yaw, float Pitch) BeforeHint(GardenSite site, GardenPuzzleRoom puzzle)
    {
        var hint = site.Furniture.Hints.FirstOrDefault(h => h.For == puzzle.Room.Index)
                   ?? throw new InvalidOperationException($"The garden step found no mural of a {puzzle.Kind.Name} puzzle.");
        var wall = hint.Panel.Wall!.Value;
        var middle = hint.Panel.Cells.ElementAt(hint.Panel.Width / 2);
        var (_, across) = wall.Locate(middle.U, middle.V);
        var back = hint.Nook >= 0 ? 2 : 4;
        return Look(site, wall.ColumnAt(-back, across), middle.Y - 1, (middle.U, middle.V), middle.Y);
    }

    // Four blocks before the closed gate, on the side the players come from
    private static (Vector3 Eye, float Yaw, float Pitch) BeforeGate(GardenSite site, GardenLink gate) =>
        Look(site, gate.ColumnAt(-4, 0), gate.FloorY + 1, gate.ColumnAt(0, 0), gate.FloorY + 2);

    // A body standing in the local column with its feet in row feetY, looking at the middle of a cell
    private static (Vector3 Eye, float Yaw, float Pitch) Look(GardenSite site, (int U, int V) stand, int feetY, (int U, int V) at,
        int atY)
    {
        var (x, z) = site.ToWorld(stand.U, stand.V);
        var (atX, atZ) = site.ToWorld(at.U, at.V);
        var eye = new Vector3(x + 0.5f, feetY + Camera.EyeHeight, z + 0.5f);
        var to = Vector3.Normalize(new Vector3(atX + 0.5f, atY + 0.5f, atZ + 0.5f) - eye);
        return (eye, MathUtils.ToDegrees(MathF.Atan2(to.Z, to.X)), MathUtils.ToDegrees(MathF.Asin(Math.Clamp(to.Y, -1f, 1f))));
    }
}
