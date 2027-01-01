using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Statues;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.VisualTest;

/// <summary>
/// A scenario's <c>garden</c> step, a place in the Lost Garden nearest the camera (for a puzzle the nearest that has it), and its <c>gardenplay</c> step, what
/// players do to its gates; both found from its layout, so a scenario films a kind of room or gate without knowing where the
/// seed put one. GL-free.
/// </summary>
internal static class ScenarioGarden
{
    /// <summary>What the step's <c>at</c> may name: three views from outside, a space of a floor or a room of one purpose, a
    /// gate or one of a kind, a statue, or a puzzle's room, a stand before or on one of its pieces, its mural, or behind a watching
    /// statue; or a stand
    /// close to the boss in the hall of the nearest garden that holds the Old Bloom or the Antlered One.</summary>
    internal static readonly string[] Places =
    [
        "air", "hill", "mouth", "entrance", "hub", "hall", "room", "stair", "gate", "approach", "bosshall", "treasury",
        "keyroom", "puzzleroom", "fightroom", "restroom", "keygate", "puzzlegate", "fightgate", "symbolgate",
        "statue", "puzzle", "piece", "onpiece", "hint", "gaze", "bloomhall", "staghall",
    ];

    /// <summary>What the step's <c>kind</c> may name: a kind of puzzle, or the waterfall that hides a key.</summary>
    internal static readonly string[] Puzzles =
        [.. GardenPuzzleKinds.All.Select(k => k.Name), GardenPuzzleKinds.Falls.Name];

    /// <summary>What a <c>gardenplay</c> step may do: finish the room at a place (or the rooms that open the gate there),
    /// put a waiting key on the floor's ring, click a gate, or solve a puzzle whose answer a scenario cannot know: turn the
    /// root channels until the water runs through, or give the holding statues what they want.</summary>
    internal static readonly string[] Plays = ["finish", "key", "click", "solve"];

    /// <summary>The eye and the look, in degrees, of the place: a view of the hill from the open air, or a stand in the
    /// <paramref name="index"/>th space (or before the gate) of that kind on <paramref name="floor"/>, looking across
    /// it. For the first puzzle of <paramref name="kind"/> (any without one) on the floor, or on either with floor 0: its
    /// room, a stand before or on its <paramref name="index"/>th piece in the order that solves it, before its mural, or past the
    /// head of its statue <paramref name="index"/> to where that looks, in the nearest garden that has such a puzzle.</summary>
    internal static (Vector3 Eye, float Yaw, float Pitch) Stand(Vector3 from, string place, int floor, int index, string? kind)
    {
        var site = Nearest(from, place switch
        {
            "puzzle" or "piece" or "onpiece" or "hint" or "gaze" => s => HasPuzzle(s, kind, floor),
            "bloomhall" => s => s.Layout.Boss != GardenBossKind.Antlered,
            "staghall" => s => s.Layout.Boss == GardenBossKind.Antlered,
            _ => null,
        });
        return place switch
        {
            "air" => Look(site, (-110, 55), site.BaseY + 50, (0, 0), site.BaseY + 30),
            "hill" => Look(site, (-85, -45), site.BaseY + 14, (-20, 0), site.BaseY + 16),
            "mouth" => Look(site, (GardenMouth.FaceU - 14, 0), site.BaseY + 3, (GardenMouth.FaceU, 0), site.BaseY + 4),
            "statue" => BeforeStatue(site, floor, index),
            "puzzle" => Across(site, PuzzleOf(site, kind, floor).Room),
            "piece" => BeforePiece(site, PuzzleOf(site, kind, floor), index),
            "onpiece" => OnPiece(site, PuzzleOf(site, kind, floor), index),
            "hint" => BeforeHint(site, PuzzleOf(site, kind, floor)),
            "gaze" => BehindStatue(site, PuzzleOf(site, kind, floor), index),
            "bloomhall" or "staghall" => BeforeBoss(site),
            _ when place.EndsWith("gate", StringComparison.Ordinal) => BeforeGate(site, FindGate(site, place, floor, index)),
            _ => InSpace(site, FindSpace(site, place, floor, index)),
        };
    }

    /// <summary>Does to the nearest garden what a <c>gardenplay</c> step names, on the side that runs the world. A puzzle to
    /// solve is of <paramref name="kind"/>, in the nearest garden that has one.</summary>
    internal static void Play(World world, string play, string place, int floor, int index, string? kind)
    {
        if (world.Landmarks.Gardens.Scenes == null) throw new InvalidOperationException("The gardenplay step needs the side that runs the world.");
        var site = Nearest(world.Camera.Position, play == "solve" ? s => HasPuzzle(s, kind, floor) : null);
        var record = world.Landmarks.Gardens.Track(site);
        switch (play)
        {
            case "key":
                var giver = site.Layout.Spaces.FirstOrDefault(s => s.Floor == floor && record.Progress.IsKeyWaiting(s.Index))
                            ?? throw new InvalidOperationException($"The gardenplay step found no key waiting on floor {floor}.");
                world.Landmarks.Gardens.TakeKey(record, giver.Index);
                break;
            case "click":
                var (u, y, v) = FindGate(site, place, floor, index).GateCells.ElementAt(MiddleCell);
                var (x, z) = site.ToWorld(u, v);
                world.Landmarks.Gardens.UseGate(x, y, z);
                break;
            case "solve":
                Solve(world, record, PuzzleOf(site, kind, floor));
                break;
            default:
                Finish(site, record.Progress, place, floor, index);
                break;
        }
    }

    // The center of a gate's nine cells
    private const int MiddleCell = 4;

    private static void Solve(World world, GardenRecord record, GardenPuzzleRoom room)
    {
        switch (room.Kind)
        {
            case RootChannels:
                RunWater(world.Landmarks.Puzzles, record, room);
                break;
            case StatueGifts:
                GiveAll(world, record.Site, room);
                break;
            default:
                throw new InvalidOperationException($"The gardenplay step cannot solve {room.Kind.Name}: click or walk through it.");
        }
    }

    // Lays into each statue's hands what it wants, whatever was in them
    private static void GiveAll(World world, GardenSite site, GardenPuzzleRoom room)
    {
        for (var i = 0; i < room.Answer.Length; i++)
        {
            var (u, y, v) = room.Pieces[i][0];
            var (x, z) = site.ToWorld(u, v);
            if (!world.Landmarks.Statues.TryFind((x, y, z), out var statue)) continue;
            world.Landmarks.Statues.SetHeld(statue, (ushort)room.Answer[i]);
            world.Landmarks.Statues.NoteUsed(new StatueUse(statue, world.LocalPlayer.LocalContext(), statue.HeldId));
        }
    }

    // Clicks every tile round to the turn that solves the puzzle, from however it lies now. The water then takes its time
    private static void RunWater(GardenPuzzles puzzles, GardenRecord record, GardenPuzzleRoom room)
    {
        var solving = ChannelGrid.SolvingTurnsOf(room);
        var looks = new List<(GardenCell Cell, ushort Block, byte State)>();
        puzzles.Of(record, room).Looks(looks);
        for (var i = 0; i < solving.Length; i++)
            for (var turn = looks[i].State; turn % ChannelGrid.Sides != solving[i]; turn++) puzzles.Click(record, room, i);
    }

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

    // The nearest garden, or the nearest that has what a step needs
    private static GardenSite Nearest(Vector3 from, Func<GardenSite, bool>? has) =>
        GardenPlacement.TryFindNearest((int)MathF.Floor(from.X), (int)MathF.Floor(from.Z), GardenConfig.LocateRings, out var site,
            has == null ? null : s => !has(s))
            ? site
            : throw new InvalidOperationException(has == null
                ? "The scenario found no Lost Garden near the camera."
                : "The scenario found no Lost Garden with such a puzzle near the camera.");

    private static bool HasPuzzle(GardenSite site, string? kind, int floor) =>
        site.Furniture.Puzzles.Any(p => IsAsked(p, kind, floor));

    private static bool IsAsked(GardenPuzzleRoom puzzle, string? kind, int floor) =>
        (kind == null || puzzle.Kind.Name == kind) && (floor == 0 || puzzle.Room.Floor == floor);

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
        var spot = site.Statues.Where(s => site.Layout.Spaces.Any(space => space.Floor == floor && space.Holds(s.U, s.Y, s.V)))
                       .ElementAtOrDefault(index)
                   ?? throw new InvalidOperationException($"The garden step found no statue {index} on floor {floor}.");
        var front = StatueBody.Forward(spot.Yaw, 0f) * 3f;
        return Look(site, (spot.U + (int)MathF.Round(front.X), spot.V + (int)MathF.Round(front.Z)), spot.Y, (spot.U, spot.V), spot.Y + 1);
    }

    // At the back of a watching statue, over its shoulder, the look along its gaze
    private static (Vector3 Eye, float Yaw, float Pitch) BehindStatue(GardenSite site, GardenPuzzleRoom puzzle, int index)
    {
        var spot = site.Statues.Where(s => puzzle.Room.Holds(s.U, s.Y, s.V)).ElementAtOrDefault(index)
                   ?? throw new InvalidOperationException($"The garden step found no statue {index} in the room of {puzzle.Kind.Name}.");
        var (origin, look) = StatueBody.Gaze(new Vector3(spot.U, spot.Y, spot.V), spot.Yaw, spot.HeadYaw, spot.HeadPitch);
        var side = Vector3.Normalize(Vector3.Cross(look, Vector3.UnitY));
        var eye = origin - Vector3.Normalize(look with { Y = 0f }) * 1.1f + side * 0.45f + new Vector3(0f, 0.35f, 0f);
        var (x, z) = site.ToWorld(0, 0);
        var (dx, dz) = (site.DirectionToWorld(1, 0), site.DirectionToWorld(0, 1));
        Vector3 World(Vector3 local) => new(x + 0.5f + local.X * dx.Item1 + local.Z * dz.Item1, local.Y,
            z + 0.5f + local.X * dx.Item2 + local.Z * dz.Item2);
        var at = puzzle.Pieces[puzzle.Answer[0]][0];
        var (from, to) = (World(eye), World(new Vector3(at.U, at.Y, at.V)));
        var way = Vector3.Normalize(to - from);
        return (from, MathUtils.ToDegrees(MathF.Atan2(way.Z, way.X)), MathUtils.ToDegrees(MathF.Asin(way.Y)));
    }

    // Above the fight and near enough to wake what sleeps in the middle
    private static (Vector3 Eye, float Yaw, float Pitch) BeforeBoss(GardenSite site)
    {
        var hall = site.Layout.BossHall;
        return Look(site, (hall.Box.CenterU - 10, hall.Box.CenterV - 8), hall.FloorY + 9, (hall.Box.CenterU, hall.Box.CenterV), hall.FloorY + 2);
    }

    private static GardenPuzzleRoom PuzzleOf(GardenSite site, string? kind, int floor) =>
        site.Furniture.Puzzles.FirstOrDefault(p => IsAsked(p, kind, floor))
        ?? throw new InvalidOperationException($"The garden step found no puzzle {kind} on floor {floor}.");

    // The flowers and a safe path's tiles go in the order of their mural. How long a path is only its garden knows, so an
    // index past its end is its last tile, and one below 0 a tile that does not hold; of the channels one below 0 is the root
    private static int PieceAt(GardenPuzzleRoom puzzle, int index) => puzzle.Kind switch
    {
        FlowerSequence => puzzle.Answer[index],
        SafePath when index < 0 => Enumerable.Range(0, puzzle.Pieces.Count).Except(puzzle.Answer).First(),
        SafePath => puzzle.Answer[Math.Min(index, puzzle.Answer.Length - 1)],
        RootChannels when index < 0 => puzzle.Pieces.Count - 1,
        _ => index,
    };

    // On top of the piece's first cell (the edge of a climb's last ledge), looking at the room's middle
    private static (Vector3 Eye, float Yaw, float Pitch) OnPiece(GardenSite site, GardenPuzzleRoom puzzle, int index)
    {
        var (box, at) = (puzzle.Room.Box, puzzle.Pieces[PieceAt(puzzle, index)][0]);
        return Look(site, (at.U, at.V), at.Y + 1, (box.CenterU, box.CenterV + 1), at.Y);
    }

    // Two blocks before the piece, one for a tile of the floor, on the side of the middle of the place it is in, looking at
    // its top cell. A hidden wall's pieces are the nooks of its floor, the easily seen one first, each seen from before its
    // patch (an index past them is the last), and a waterfall's water from before the pool's rim
    private static (Vector3 Eye, float Yaw, float Pitch) BeforePiece(GardenSite site, GardenPuzzleRoom puzzle, int index)
    {
        if (puzzle.Kind is Waterfall && index == Waterfall.WaterPiece) return BeforePool(site, puzzle);
        var room = puzzle.Room;
        if (puzzle.Kind is HiddenWall)
        {
            var nook = puzzle.Nooks[Math.Min(index, puzzle.Nooks.Count - 1)];
            return Look(site, nook.Wall.ColumnAt(-2, nook.PatchAt), nook.FloorY + 1, nook.Wall.ColumnAt(0, nook.PatchAt),
                nook.FloorY + GardenNook.PatchRows);
        }
        var at = puzzle.Pieces[PieceAt(puzzle, index)][^1];
        var around = site.Layout.Spaces.FirstOrDefault(s => s.Holds(at.U, at.Y, at.V)) ?? room;
        var back = at.Y == room.FloorY ? 1 : 2;
        int du = around.Box.CenterU - at.U, dv = around.Box.CenterV - at.V;
        var stand = Math.Abs(du) > Math.Abs(dv) ? (at.U + back * Math.Sign(du), at.V) : (at.U, at.V + back * Math.Sign(dv));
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

    // Four blocks before the middle of the mural
    private static (Vector3 Eye, float Yaw, float Pitch) BeforeHint(GardenSite site, GardenPuzzleRoom puzzle)
    {
        var hint = site.Furniture.Hints.FirstOrDefault(h => h.For == puzzle.Room.Index)
                   ?? throw new InvalidOperationException($"The garden step found no mural of a {puzzle.Kind.Name} puzzle.");
        var wall = hint.Panel.Wall!.Value;
        var middle = hint.Panel.Cells.ElementAt(hint.Panel.Width / 2);
        var (_, across) = wall.Locate(middle.U, middle.V);
        return Look(site, wall.ColumnAt(-4, across), middle.Y - 1, (middle.U, middle.V), middle.Y);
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
