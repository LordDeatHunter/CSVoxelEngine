using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// How a floor's key is hidden (<see cref="GardenRoomPurpose.Falls"/>): a fall of restoring water down a small cliff into a
/// raised pool, and somewhere on the floor, in plain sight on a pedestal, a petrified key. Thrown into the water it turns
/// back into the room's small key, which opens a key gate like any other; the room itself opens nothing. The pedestal
/// stands in a place sure to be reached first, and its key grows back (<see cref="LiveWaterfall"/>), so nothing a player does with the item
/// can lock the room. The water is a still fluid in a basin of site-locked rock: the pool stands on the floor behind a rim
/// one block high, over a glowing bed that takes the turf's place, so the shell under it stays whole.
/// Its hint is the room itself, petrified but round the water (<see cref="PetrifiedRoom"/>), so it hangs no mural.
/// </summary>
public sealed class Waterfall : IGardenPuzzle
{
    /// <summary>The pieces: the pedestal with the petrified key, and every cell of the water.</summary>
    internal const int PedestalPiece = 0;
    internal const int WaterPiece = 1;

    // The cliff is two rows deep: a wall of rock and, before it, the fall between two shoulders
    private const int CliffRows = 2;
    private const int FallHalf = 1;
    // The most rows the cliff rises over the floor; it always ends under the lamps
    private const int CrestRows = 6;

    // The basins tried, the widest and deepest first: how far it reaches to either side, and the rows of open pool
    private static readonly (int Half, int PoolRows)[] Sizes = [(3, 2), (3, 1), (2, 1)];

    public string Name => "waterfall";
    public bool LaysFirst => true;

    public bool Fits(GardenRoomSketch room) => TryPlace(room, out _) && KeySpots(room).Count > 0;

    public void Furnish(GardenRoomSketch room)
    {
        var spots = KeySpots(room);
        if (!TryPlace(room, out var basin) || spots.Count == 0)
            throw new InvalidOperationException($"Room {room.Room.Index} lost the place for its waterfall.");

        var pedestal = spots[room.Rng.NextInt(spots.Count)];
        room.Put(pedestal, WaterfallBlocks.Pedestal);
        room.Clear(pedestal with { Y = pedestal.Y + 1 });
        room.AddPiece(pedestal);

        LayCliff(room, basin);
        room.AddPiece([.. LayFall(room, basin), .. LayPool(room, basin)]);

        // The key comes up in the pool's last row, in reach from the rim, and nothing hangs in its way
        var key = basin.CellAt(room, CliffRows + basin.PoolRows, 0, 1);
        room.KeyOver = key;
        for (var h = 1; h <= 2; h++) room.Clear(key with { Y = key.Y + h });
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveWaterfall(room);

    // Where the pedestal may stand; not in a rest room, whose statue would take the cell
    private static List<GardenCell> KeySpots(GardenRoomSketch room) => room.SpotsAlongWalls().FindAll(cell =>
        !room.Layout.Spaces.Any(s => s.Purpose == GardenRoomPurpose.Rest && s.Holds(cell.U, cell.Y, cell.V)));

    private static int CrestOf(GardenRoomSketch room) =>
        Math.Min(CrestRows, GardenLights.LampY(room.Room) - room.Room.FloorY - 1);

    // The rock behind the fall, its shoulders and its lip, lower and more broken toward the sides
    private static void LayCliff(GardenRoomSketch room, Basin basin)
    {
        var crest = CrestOf(room);
        for (var a = -basin.Half; a <= basin.Half; a++)
        {
            var beyond = Math.Abs(a) - FallHalf;
            var back = beyond <= 0 ? crest : crest - 2 * beyond + 1 - room.Rng.NextInt(2);
            var front = beyond <= 0 ? 0 : Math.Max(1, crest - 2 * beyond - room.Rng.NextInt(2));
            for (var h = 1; h <= back; h++) room.Put(basin.CellAt(room, 1, a, h), RockOf(room));
            for (var h = 1; h <= front; h++) room.Put(basin.CellAt(room, CliffRows, a, h), RockOf(room));
            if (beyond <= 0) room.Put(basin.CellAt(room, CliffRows, a, crest), WaterfallBlocks.Rock);
        }
    }

    private static List<GardenCell> LayFall(GardenRoomSketch room, Basin basin)
    {
        var fall = new List<GardenCell>();
        for (var a = -FallHalf; a <= FallHalf; a++)
        {
            room.Put(basin.CellAt(room, CliffRows, a, 0), WaterfallBlocks.PoolBed);
            for (var h = 1; h < CrestOf(room); h++)
            {
                var cell = basin.CellAt(room, CliffRows, a, h);
                room.PutState(cell, WaterfallBlocks.Water, FluidState.Falling);
                fall.Add(cell);
            }
        }
        return fall;
    }

    // The open water on its bed and the rim round it, whose two front corners are left out
    private static List<GardenCell> LayPool(GardenRoomSketch room, Basin basin)
    {
        var pool = new List<GardenCell>();
        for (var row = 1; row <= basin.PoolRows + 1; row++)
        for (var a = -basin.Half; a <= basin.Half; a++)
        {
            var side = Math.Abs(a) == basin.Half;
            var front = row > basin.PoolRows;
            if (side && front) continue;
            var cell = basin.CellAt(room, CliffRows + row, a, 1);
            if (side || front)
            {
                room.Put(cell, RockOf(room));
                continue;
            }
            room.Put(cell with { Y = cell.Y - 1 }, WaterfallBlocks.PoolBed);
            room.PutState(cell, WaterfallBlocks.Water, FluidState.Source);
            pool.Add(cell);
        }
        return pool;
    }

    private static ushort RockOf(GardenRoomSketch room) =>
        room.Rng.NextFloat() < 0.7f ? WaterfallBlocks.Rock : GardenPalette.Cobble;

    // The largest basin that fits, as near the middle of its wall as the doorways allow
    private static bool TryPlace(GardenRoomSketch room, out Basin basin)
    {
        basin = default;
        // The climb room keeps its height for a climb
        if (room.Room.IsTall) return false;
        var turn = room.Rng.NextInt(4);
        foreach (var (half, poolRows) in Sizes)
        {
            var best = int.MaxValue;
            for (var i = 0; i < 4; i++)
            {
                var wall = new GardenFace(room.Room.Box, (turn + i) % 4);
                var (from, to) = wall.Span;
                for (var middle = from + half; middle + half <= to; middle++)
                {
                    var off = Math.Abs(2 * middle - from - to);
                    var tried = new Basin(wall, middle, half, poolRows);
                    if (off >= best || !IsClear(room, tried)) continue;
                    best = off;
                    basin = tried;
                }
            }
            if (best != int.MaxValue) return true;
        }
        return false;
    }

    // Whether the whole basin stands on open floor: out of the doorways' lanes, off the middle, and with nothing of the
    // room's nook in it
    private static bool IsClear(GardenRoomSketch room, Basin basin)
    {
        var box = room.Room.Box;
        for (var depth = 1; depth <= CliffRows + basin.PoolRows + 1; depth++)
        for (var a = -basin.Half; a <= basin.Half; a++)
        {
            var cell = basin.CellAt(room, depth, a, 1);
            if (!box.Holds(cell.U, cell.V) || GardenDressing.IsDoorLane(room.Layout, room.Room, cell.U, cell.V, margin: 0)
                || (cell.U == box.CenterU && (cell.V == box.CenterV || cell.V == box.CenterV + 1)))
                return false;
            for (var h = 0; h < CrestRows; h++)
                if (room.IsTaken(cell with { Y = cell.Y + h })) return false;
        }
        return true;
    }

    // A basin against a wall: the column it is centered on, how far it reaches to either side and its rows of open pool
    private readonly record struct Basin(GardenFace Wall, int Middle, int Half, int PoolRows)
    {
        // The cell "depth" steps out from the wall (1 is the edge column), "a" columns off the middle, "h" rows over the floor
        internal GardenCell CellAt(GardenRoomSketch room, int depth, int a, int h)
        {
            var (u, v) = Wall.ColumnAt(-depth, Middle + a);
            return new GardenCell(u, room.Room.FloorY + h, v);
        }
    }
}
