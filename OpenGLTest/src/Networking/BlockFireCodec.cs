using System.Collections.Generic;
using System.IO;
using VoxelEngine.Simulation.Fire;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.BlockFire"/> frame, the only writer and reader of its fields: <c>(int count)</c>, then per
/// change <c>(int x, int y, int z, byte op)</c>. Op 0 sets the cell on fire and is followed by
/// <c>(float elapsed, float duration, byte face)</c>, the face <see cref="BurningCell.NoFace"/> for a burning block or
/// the struck face of a strike's small flame; any other op ends the fire there, as <see cref="FireEnd"/> + 1 (burnt
/// through, doused, gone). The server sends every burning cell on join and each change after
/// (<see cref="BlockFireManager.DrainJournal"/>); a client applies them to its mirror
/// (<see cref="BlockFireManager.ApplyNet"/>), which draws the same flames. The reader refuses a count past
/// <see cref="MaxChanges"/>, clocks that are not finite, a duration that is not positive, and an unknown op or face,
/// as <see cref="InvalidDataException"/>.
/// </summary>
public static class BlockFireCodec
{
    /// <summary>The most changes one frame may carry; a longer list goes out as several frames.</summary>
    public const int MaxChanges = 4096;

    private const byte SetOp = 0;

    /// <summary>Writes the changes <paramref name="start"/>.. of <paramref name="changes"/>, at most
    /// <see cref="MaxChanges"/>; returns how many it wrote.</summary>
    public static int Write(PacketWriter writer, IReadOnlyList<FireChange> changes, int start = 0)
    {
        var count = System.Math.Min(changes.Count - start, MaxChanges);
        writer.Write(count);
        for (var i = start; i < start + count; i++)
        {
            var change = changes[i];
            writer.Write(change.X);
            writer.Write(change.Y);
            writer.Write(change.Z);
            if (change.Cell is not { } cell)
            {
                writer.Write((byte)((byte)change.End + 1));
                continue;
            }
            writer.Write(SetOp);
            writer.Write(cell.Elapsed);
            writer.Write(cell.Duration);
            writer.Write(cell.Face);
        }
        return count;
    }

    /// <summary>Reads a frame's changes into <paramref name="into"/> (cleared first).</summary>
    public static void Read(PacketReader reader, List<FireChange> into)
    {
        into.Clear();
        var count = reader.ReadInt();
        if (count < 0 || count > MaxChanges)
            throw new InvalidDataException($"block fire frame of {count} changes");
        for (var i = 0; i < count; i++)
        {
            var x = reader.ReadInt();
            var y = reader.ReadInt();
            var z = reader.ReadInt();
            var op = reader.ReadByte();
            if (op != SetOp)
            {
                if (op > (byte)FireEnd.Gone + 1) throw new InvalidDataException($"block fire op {op}");
                into.Add(new FireChange(x, y, z, null, (FireEnd)(op - 1)));
                continue;
            }
            var elapsed = reader.ReadFloat();
            var duration = reader.ReadFloat();
            var face = reader.ReadByte();
            if (!float.IsFinite(elapsed) || elapsed < 0f || !float.IsFinite(duration) || duration <= 0f)
                throw new InvalidDataException("block fire clocks are not finite and positive");
            if (face > 5 && face != BurningCell.NoFace) throw new InvalidDataException($"block fire face {face}");
            into.Add(new FireChange(x, y, z, new BurningCell { Elapsed = elapsed, Duration = duration, Face = face }, FireEnd.Gone));
        }
    }
}
