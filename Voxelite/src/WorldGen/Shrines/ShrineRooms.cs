using System;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>What stands in each room of a shrine's way down: the traps, the bowls, the treasure and the beasts' nest, and
/// what all of them share (pillars and fires in the corners, a band of spirals under the ceiling).</summary>
internal static class ShrineRooms
{
    /// <summary>The columns of the widest room, wall to wall.</summary>
    internal const int Across = 11;

    /// <summary>The walls of a piece, floor and ceiling with them.</summary>
    internal static void BuildWalls(ShrineCanvas canvas, in ShrinePiece piece)
    {
        if (piece.IsPassage)
        {
            var frame = piece.Frame;
            const int half = ShrinePiece.HalfWidth + 1;
            for (var i = 0; i < piece.Size; i++)
            for (var u = -half; u <= half; u++)
            for (var h = piece.LevelAt(i) - piece.Y - 1; h <= piece.TopAt(i) - piece.Y + 1; h++)
                canvas.Wall(frame.At(u, h, i));
            return;
        }
        for (var dx = -piece.Size - 1; dx <= piece.Size + 1; dx++)
        for (var dz = -piece.Size - 1; dz <= piece.Size + 1; dz++)
        for (var h = -1; h <= piece.Height; h++)
        {
            var wall = Math.Abs(dx) > piece.Size || Math.Abs(dz) > piece.Size;
            var at = (piece.X + dx, piece.Y + h, piece.Z + dz);
            if (wall && h == piece.Height - 1 && piece.Part != ShrinePart.Landing) canvas.Set(at, ShrinePalette.Fret);
            else canvas.Wall(at);
        }
    }

    /// <summary>Opens a passage through every wall built so far and lays its stairs.</summary>
    internal static void OpenPassage(ShrineCanvas canvas, in ShrinePiece piece)
    {
        var frame = piece.Frame;
        for (var i = 0; i < piece.Size; i++)
        for (var u = -ShrinePiece.HalfWidth; u <= ShrinePiece.HalfWidth; u++)
        {
            var level = piece.LevelAt(i) - piece.Y;
            for (var h = level; h <= piece.TopAt(i) - piece.Y; h++) canvas.Clear(frame.At(u, h, i));
            if (piece.IsStep(i)) canvas.Set(frame.At(u, level, i), ShrinePalette.Stairs, frame.Forward);
        }
    }

    /// <summary>Clears a room and sets it out.</summary>
    internal static void Furnish(ShrineCanvas canvas, in ShrinePiece room, ShrineFeatures features)
    {
        for (var dx = -room.Size; dx <= room.Size; dx++)
        for (var dz = -room.Size; dz <= room.Size; dz++)
        for (var h = 0; h < room.Height; h++)
            canvas.Clear((room.X + dx, room.Y + h, room.Z + dz));

        if (room.Part == ShrinePart.Landing)
        {
            // A fire in the outer corner, so the next flight can be seen from this one
            var side = room.InX + room.DX != 0 || room.InZ + room.DZ != 0 ? (-room.InX, -room.InZ) : (-room.InZ, room.InX);
            canvas.Set(new ShrineFrame(room.X, room.Y, room.Z, side.Item1, side.Item2).At(0, 2, 2), ShrinePalette.Brazier);
            return;
        }

        foreach (var cx in (ReadOnlySpan<int>)[-room.Size, room.Size])
        foreach (var cz in (ReadOnlySpan<int>)[-room.Size, room.Size])
        for (var h = 0; h < room.Height; h++)
        {
            var lit = h == 2 && (room.Part is ShrinePart.Treasure or ShrinePart.Puzzle || cx == cz);
            canvas.Set((room.X + cx, room.Y + h, room.Z + cz), lit ? ShrinePalette.Brazier : ShrinePalette.Pillar);
        }

        var (first, second) = FreeSides(room);
        switch (room.Part)
        {
            case ShrinePart.Treasure: FurnishTreasure(canvas, first, second, room, features); break;
            case ShrinePart.Puzzle: FurnishPuzzle(canvas, first, second, room, features); break;
            case ShrinePart.Darts: FurnishDarts(canvas, first, room, features); break;
            case ShrinePart.Spikes: FurnishSpikes(canvas, room); break;
            case ShrinePart.Nest: FurnishNest(canvas, first, second, room, features); break;
        }
    }

    // The frames of the two sides no door is in, from the room's middle toward each
    private static (ShrineFrame First, ShrineFrame Second) FreeSides(in ShrinePiece room)
    {
        Span<(int X, int Z)> free = stackalloc (int, int)[4];
        var count = 0;
        foreach (var (dx, dz) in (ReadOnlySpan<(int, int)>)[(1, 0), (0, 1), (-1, 0), (0, -1)])
            if ((dx, dz) != (room.InX, room.InZ) && (dx, dz) != (room.DX, room.DZ)) free[count++] = (dx, dz);
        return (new ShrineFrame(room.X, room.Y, room.Z, free[0].X, free[0].Z), new ShrineFrame(room.X, room.Y, room.Z, free[1].X, free[1].Z));
    }

    /// <summary>Hangs the two doors: the last column of the runs up into the treasure room and the puzzle room.</summary>
    internal static void HangDoor(ShrineCanvas canvas, in ShrinePiece run, ShrineFeatures features)
    {
        for (var h = ShrinePiece.Headroom - 1; h >= 0; h--)
        for (var u = -ShrinePiece.HalfWidth; u <= ShrinePiece.HalfWidth; u++)
        {
            var at = run.Frame.At(u, h, run.Size - 1);
            canvas.Set(at, ShrinePalette.Door);
            features.DoorCells.Add(at);
        }
    }

    /// <summary>Sets the bolt in the middle of the lower door, which can only be reached from the lower shrine.</summary>
    internal static void SetBolt(ShrineCanvas canvas, in ShrinePiece run, ShrineFeatures features)
    {
        features.Bolt = run.Frame.At(0, 1, run.Size - 1);
        canvas.Set(features.Bolt, ShrinePalette.DoorBolt);
    }

    private static void FurnishTreasure(ShrineCanvas canvas, in ShrineFrame side, in ShrineFrame other, in ShrinePiece room,
        ShrineFeatures features)
    {
        // The chest under a mask, on a step between two heaps of jade
        var metals = ShrinePalette.HoardMetals;
        var metal = metals[SplitMix64.Mix(canvas.Hash + 73) % (ulong)metals.Length];
        foreach (var u in (ReadOnlySpan<int>)[-1, 1]) canvas.Set(side.At(u, 0, room.Size), metal);
        ShrineCarvings.InRow(canvas, side, 0, 0, room.Size, back: true);
        features.Treasure = side.At(0, 1, room.Size);
        canvas.Set(features.Treasure, ShrinePalette.Chest, (byte)(side.Back | ShrinePalette.TreasureTier << 2));
        ShrineCarvings.InRow(canvas, side, 0, 3, room.Size + 1, back: true);
        foreach (var u in (ReadOnlySpan<int>)[-2, 2])
        {
            canvas.Set(side.At(u, 0, room.Size), ShrinePalette.Jade);
            ShrineCarvings.InRow(canvas, side, u, 2, room.Size + 1, back: true);
        }
        foreach (var u in (ReadOnlySpan<int>)[-2, 0, 2])
        {
            canvas.Set(other.At(u, 0, room.Size), u == 0 ? ShrinePalette.Jade : ShrinePalette.Urn);
            ShrineCarvings.InRow(canvas, other, u, 2, room.Size + 1, back: true);
        }
    }

    private static void FurnishPuzzle(ShrineCanvas canvas, in ShrineFrame side, in ShrineFrame other, in ShrinePiece room,
        ShrineFeatures features)
    {
        var (wanted, start) = ShrineNumbers.Roll(SplitMix64.Mix(canvas.Hash + 71));
        features.Wanted = wanted;
        for (var i = 0; i < ShrineNumbers.Bowls; i++)
        {
            // From the left to the right as somebody facing them sees them
            var u = (i - 1) * 3;
            var bowl = side.At(u, 0, room.Size - 1);
            canvas.Set(bowl, ShrinePalette.Bowl, start[i]);
            features.Bowls.Add(bowl);
            canvas.Set(side.At(u, 1, room.Size + 1), ShrinePalette.Tablet, (byte)(wanted[i] - 1));
            ShrineCarvings.InRow(canvas, side, u, 2, room.Size + 1, back: true);
        }
        canvas.Set(other.At(0, 1, room.Size + 1), ShrinePalette.Legend);
        foreach (var u in (ReadOnlySpan<int>)[-3, 3]) ShrineCarvings.InRow(canvas, other, u, 2, room.Size + 1, back: true);
        canvas.Set(other.At(0, 2, room.Size + 1), ShrinePalette.Fret);
    }

    private static void FurnishDarts(ShrineCanvas canvas, in ShrineFrame side, in ShrinePiece room, ShrineFeatures features)
    {
        foreach (var u in (ReadOnlySpan<int>)[-2, 0, 2])
        {
            var mask = side.At(u, 1, room.Size + 1);
            canvas.Set(mask, ShrinePalette.DartMask);
            features.Masks.Add(new ShrineMask(mask.X, mask.Y, mask.Z, -side.DX, -side.DZ));
            for (var v = -room.Size; v <= room.Size; v++)
            {
                var tile = side.At(u, -1, v);
                if (canvas.Roll(tile, 11) < 0.55f) canvas.Set(tile, ShrinePalette.ToadTile);
            }
        }
    }

    private static void FurnishSpikes(ShrineCanvas canvas, in ShrinePiece room)
    {
        for (var dx = -room.Size + 1; dx < room.Size; dx++)
        for (var dz = -room.Size + 1; dz < room.Size; dz++)
        {
            var tile = (room.X + dx, room.Y - 1, room.Z + dz);
            if (canvas.Roll(tile, 12) < 0.45f) canvas.Set(tile, ShrinePalette.SpikeTrap);
        }
        // Somebody was here before
        canvas.Set((room.X + room.Size - 1, room.Y, room.Z - room.Size), ShrinePalette.Skull);
    }

    private static void FurnishNest(ShrineCanvas canvas, in ShrineFrame side, in ShrineFrame other, in ShrinePiece room,
        ShrineFeatures features)
    {
        var chest = side.At(0, 0, room.Size);
        canvas.Set(chest, ShrinePalette.Chest, (byte)(side.Back | ShrinePalette.RoomTier << 2));
        canvas.Set(side.At(-2, 0, room.Size), ShrinePalette.Pot);
        canvas.Set(side.At(2, 0, room.Size), ShrinePalette.Urn);
        canvas.Set(other.At(1, 0, room.Size), ShrinePalette.Skull);
        for (var dx = -room.Size; dx <= room.Size; dx++)
        for (var dz = -room.Size; dz <= room.Size; dz++)
        for (var h = 2; h < room.Height; h++)
        {
            var at = (room.X + dx, room.Y + h, room.Z + dz);
            var edges = (Math.Abs(dx) == room.Size ? 1 : 0) + (Math.Abs(dz) == room.Size ? 1 : 0) + (h == room.Height - 1 ? 1 : 0);
            if (edges > 0 && canvas.BlockAt(at) == BlockType.Air && canvas.Roll(at, 13) < 0.09f * edges) canvas.Set(at, ShrinePalette.Cobweb);
        }
        var centipede = (canvas.Hash >> 9 & 1) == 0;
        Lair(features, side.At(0, 0, 1), centipede ? ShrineBeast.Centipede : ShrineBeast.Spider);
        Lair(features, other.At(0, 0, 2), centipede ? ShrineBeast.Spiderling : ShrineBeast.Spider);
        Lair(features, other.At(-2, 0, 1), ShrineBeast.Spiderling);
    }

    private static void Lair(ShrineFeatures features, (int X, int Y, int Z) at, ShrineBeast beast) =>
        features.Lairs.Add(new ShrineLair(at.X, at.Y, at.Z, beast));
}
