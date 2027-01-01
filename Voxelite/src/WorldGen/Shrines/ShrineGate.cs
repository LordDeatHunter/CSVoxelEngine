using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// The shrine in the underground jungle, the upper one's match built into the wall of a hall: a stepped foot, a porch of
/// pillars under a row of masks, and behind its doorway the waystone's room, which the way down comes into from the back. In
/// its frame (0, 0, 0) is the front of the porch, h 0 the room's floor, and v runs out into the hall.
/// </summary>
internal static class ShrineGate
{
    // The room inside its walls
    private const int RoomHalf = 4;
    private const int RoomBack = -12;
    private const int RoomFront = -4;
    private const int RoomHeight = 6;

    // The steps of the front, and with them the first column of the hall's own ground
    private const int Steps = 3;
    private const int Apron = Steps + 1;

    private const int Half = 9;
    private const int Back = -14;
    private const int Footing = 9;
    private const int Top = 11;

    /// <summary>The waystone's column.</summary>
    internal const int StoneV = (RoomBack + RoomFront) / 2;

    /// <summary>Everything it writes and the ground before its steps, in the world.</summary>
    internal static ShrineBox Bounds(in ShrineFrame frame) => frame.Box(-Half, -Footing, Back, Half, Top, Apron + 4);

    /// <summary>The hall's first own ground before the steps, the cell a walker coming out stands in.</summary>
    internal static (int X, int Y, int Z) Foot(in ShrineFrame frame) => frame.At(0, -Steps, Apron);

    /// <summary>The frame of the way at the room's back door, running into the rock.</summary>
    internal static ShrineFrame BackDoor(in ShrineFrame frame)
    {
        var (x, y, z) = frame.At(0, 0, RoomBack - 1);
        return new ShrineFrame(x, y, z, -frame.DX, -frame.DZ);
    }

    /// <summary>The places along the walls of <paramref name="hall"/> it can stand at, in an order of the shrine's own.</summary>
    internal static IEnumerable<ShrineFrame> PlacesIn(JungleHall hall, ulong hash)
    {
        const int spots = 2 * JungleShrineConfig.GateReach / JungleShrineConfig.GateStep + 1;
        const int all = 4 * spots;
        // A step coprime with the count walks through every place once
        var start = (int)(SplitMix64.Mix(hash) % all);
        for (var i = 0; i < all; i++)
        {
            var pick = (start + i * 23) % all;
            var (dx, dz) = (pick / spots) switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), _ => (0, -1) };
            var aside = pick % spots * JungleShrineConfig.GateStep - JungleShrineConfig.GateReach;
            int x = (int)hall.X - dz * aside, z = (int)hall.Z + dx * aside;
            if (TryPlace(x, z, dx, dz, (int)hall.Radius + 30, out var frame)) yield return frame;
        }
    }

    // From (x, z) back to the wall behind it, against the way the front will look
    private static bool TryPlace(int x, int z, int dx, int dz, int reach, out ShrineFrame frame)
    {
        frame = default;
        var foot = -1;
        for (var back = 0; back < reach; back++)
        {
            var column = UnderJungleLand.ColumnAt(x - dx * back, z - dz * back);
            if (!column.IsOpen) break;
            if (column.Roof - column.Floor + 1 >= JungleShrineConfig.GateHeadroom) foot = back;
        }
        for (var nearer = 0; nearer <= 4 && foot - nearer > 0; nearer += 2)
        {
            int fx = x - dx * (foot - nearer), fz = z - dz * (foot - nearer);
            var floor = UnderJungleLand.ColumnAt(fx, fz).Floor;
            frame = new ShrineFrame(fx - dx * Apron, floor + Steps, fz - dz * Apron, dx, dz);
            if (Stands(frame)) return true;
        }
        return false;
    }

    private static bool Stands(in ShrineFrame frame)
    {
        var floor = frame.Y - Steps;
        for (var v = Apron; v <= Apron + 5; v++)
        for (var u = -3; u <= 3; u++)
        {
            var (x, _, z) = frame.At(u, 0, v);
            if (!UnderJungleLand.IsOpenFloor(x, z, 5) || Math.Abs(UnderJungleLand.ColumnAt(x, z).Floor - floor) > 1) return false;
        }
        for (var v = Back - 1; v < Apron; v++)
        for (var u = -Half - 1; u <= Half + 1; u++)
        {
            var (x, _, z) = frame.At(u, 0, v);
            var column = UnderJungleLand.ColumnAt(x, z);
            if (!column.IsOpen) continue;
            if (column.HasWater || column.Burrowed || column.FallTop != LandColumn.None
                || column.Floor < frame.Y - Footing + 1 || column.Floor > frame.Y + 4 || UnderJungleMires.Holds(x, z)) return false;
        }
        return IsOnTheWay(frame);
    }

    // Whether a walker coming out can go on into the hall: enough ground, a step up or down at a time
    private static bool IsOnTheWay(in ShrineFrame frame)
    {
        var (x, _, z) = frame.At(0, 0, Apron);
        var seen = new HashSet<(int, int)> { (x, z) };
        var queue = new Queue<(int X, int Z)>([(x, z)]);
        while (queue.TryDequeue(out var at))
        {
            if (seen.Count >= JungleShrineConfig.GateWalkColumns) return true;
            var here = UnderJungleLand.ColumnAt(at.X, at.Z);
            foreach (var (dx, dz) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                int nx = at.X + dx, nz = at.Z + dz;
                if (seen.Contains((nx, nz)) || frame.Local(nx, nz).V < Apron && Math.Abs(frame.Local(nx, nz).U) <= Half) continue;
                if (!UnderJungleLand.IsOpenFloor(nx, nz) || Math.Abs(UnderJungleLand.ColumnAt(nx, nz).Floor - here.Floor) > 1) continue;
                seen.Add((nx, nz));
                queue.Enqueue((nx, nz));
            }
        }
        return false;
    }

    internal static void Build(ShrineCanvas canvas, ShrineFrame frame)
    {
        for (var u = -Half; u <= Half; u++)
        for (var v = Back; v < Apron; v++)
        {
            // The foot, two rows broad and a narrower one on it, down to the ground
            var inner = Math.Abs(u) <= 7 && v <= 0;
            var (x, _, z) = frame.At(u, 0, v);
            var land = UnderJungleLand.ColumnAt(x, z);
            if (v < Steps)
                for (var h = inner ? -1 : -2; h >= -Footing; h--)
                {
                    if (h < -Steps && (!land.IsOpen || frame.Y + h < land.Floor - 1)) break;
                    var at = frame.At(u, h, v);
                    var edge = h == -1 ? Math.Abs(u) == 7 || v == 0 : h == -2 && (Math.Abs(u) == Half || v == Steps - 1);
                    if (edge && h >= -2) canvas.Set(at, ShrinePalette.Fret);
                    else canvas.Wall(at, 0.3f);
                }
            if (inner) BuildColumn(canvas, frame, u, v);
        }
        BuildSteps(canvas, frame);
        BuildCrown(canvas, frame);
    }

    // The stone over the foot: the room's walls, the porch and its roof
    private static void BuildColumn(ShrineCanvas canvas, in ShrineFrame frame, int u, int v)
    {
        for (var h = 0; h <= RoomHeight; h++)
        {
            var at = frame.At(u, h, v);
            if (h == RoomHeight) canvas.Set(at, Math.Abs(u) == 7 || v == 0 ? ShrinePalette.Fret : ShrinePalette.Stone);
            else if (v >= -1)
            {
                if (h == RoomHeight - 1 && v == 0 && u % 3 == 0) ShrineCarvings.InRow(canvas, frame, u, h, v);
                else if (h == RoomHeight - 1) canvas.Set(at, ShrinePalette.Stone);
                else if (v == 0 && Math.Abs(u) is 3 or 6) canvas.Set(at, ShrinePalette.Pillar);
                else canvas.Clear(at);
            }
            else if (v == -2 && h == 2 && Math.Abs(u) is 3 or 5) ShrineCarvings.InRow(canvas, frame, u, h, v);
            else canvas.Wall(at, 0.15f);
        }
    }

    private static void BuildSteps(ShrineCanvas canvas, in ShrineFrame frame)
    {
        for (var step = 0; step < Steps; step++)
        for (var u = -2; u <= 2; u++)
        {
            var v = 1 + step;
            canvas.Set(frame.At(u, -1 - step, v), ShrinePalette.Stairs, frame.Back);
            for (var h = -step; h <= RoomHeight - 2; h++) canvas.Clear(frame.At(u, h, v));
        }
        foreach (var u in (ReadOnlySpan<int>)[-3, 3])
        {
            for (var v = 1; v <= Steps; v++)
            for (var h = 0; h <= RoomHeight - 2; h++) canvas.Clear(frame.At(u, h, v));
            canvas.Set(frame.At(u, -1, 2), ShrinePalette.Pillar);
            canvas.Set(frame.At(u, 0, 2), ShrinePalette.Brazier);
        }
    }

    // The second tier over the roof and the comb on it, which a low hall's rock swallows
    private static void BuildCrown(ShrineCanvas canvas, in ShrineFrame frame)
    {
        for (var u = -5; u <= 5; u++)
        for (var v = Back + 2; v <= -1; v++)
        for (var h = RoomHeight + 1; h <= RoomHeight + 2; h++)
        {
            var edge = Math.Abs(u) == 5 || v == -1;
            if (edge && h == RoomHeight + 2) canvas.Set(frame.At(u, h, v), ShrinePalette.Fret);
            else if (v == -1 && u % 2 == 0) ShrineCarvings.InRow(canvas, frame, u, h, v);
            else canvas.Wall(frame.At(u, h, v), 0.35f);
        }
        for (var u = -3; u <= 3; u++)
        for (var h = RoomHeight + 3; h <= Top; h++)
        {
            if (h == Top && Math.Abs(u) > 1) continue;
            if (h == RoomHeight + 4 && u % 2 == 0) ShrineCarvings.Mask(canvas, frame.At(u, h, -4), frame.DX, frame.DZ);
            else canvas.Set(frame.At(u, h, -4), ShrinePalette.Fret);
        }
    }

    /// <summary>Clears the waystone's room and its doorway and sets it out. Returns the waystone's lower cell.</summary>
    internal static (int X, int Y, int Z) Hollow(ShrineCanvas canvas, ShrineFrame frame)
    {
        for (var u = -RoomHalf; u <= RoomHalf; u++)
        for (var v = RoomBack; v <= RoomFront; v++)
        for (var h = 0; h < RoomHeight; h++)
        {
            var corner = Math.Abs(u) == RoomHalf && (v == RoomBack || v == RoomFront || v == StoneV);
            if (corner) canvas.Set(frame.At(u, h, v), h == 2 ? ShrinePalette.Brazier : ShrinePalette.Pillar);
            else canvas.Clear(frame.At(u, h, v));
        }
        for (var u = -1; u <= 1; u++)
        for (var v = RoomFront + 1; v <= -2; v++)
        for (var h = 0; h <= 3; h++)
            canvas.Clear(frame.At(u, h, v));
        // Masks look at the stone from both sides, serpents run round under the ceiling
        for (var v = RoomBack; v <= RoomFront; v++)
        foreach (var u in (ReadOnlySpan<int>)[-RoomHalf - 1, RoomHalf + 1])
        {
            canvas.Set(frame.At(u, RoomHeight - 1, v), ShrinePalette.Fret);
            if (Math.Abs(v - StoneV) == 2) ShrineCarvings.Mask(canvas, frame.At(u, 2, v), -frame.DZ, frame.DX);
        }

        // A dais of steps, one row higher where the stone's halves would lie in two chunks
        var rows = (frame.Y + 1 & Chunk.SizeMask) == Chunk.SizeMask ? 2 : 1;
        for (var du = -1; du <= 1; du++)
        for (var dv = -1; dv <= 1; dv++)
        {
            var at = frame.At(du, 0, StoneV + dv);
            if (du == 0 && dv == 0)
                for (var h = 0; h < rows; h++) canvas.Set(frame.At(0, h, StoneV), ShrinePalette.Carved);
            else if (du != 0 && dv != 0) canvas.Set(at, ShrinePalette.GlowMoss);
            else canvas.Set(at, ShrinePalette.Stairs, ShrineFrame.FacingOf(frame.DZ * du - frame.DX * dv, -frame.DX * du - frame.DZ * dv));
        }
        var stone = frame.At(0, rows, StoneV);
        canvas.Set(stone, ShrinePalette.Waystone, frame.Forward);
        canvas.Set(frame.At(0, rows + 1, StoneV), ShrinePalette.WaystoneUpper, frame.Forward);
        return stone;
    }
}
