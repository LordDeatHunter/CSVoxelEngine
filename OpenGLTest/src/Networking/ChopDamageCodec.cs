using System.Collections.Generic;
using System.IO;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.ChopDamage"/> frame, the only writer and reader of its fields: <c>(int count)</c>, then per
/// cell <c>(int x, int y, int z, float damage, byte face)</c>, a damage of 0 clearing the cell. The server sends every
/// chopped cell on join and each change after; the client stores them in its <see cref="WoodDamage"/>, which its mesher
/// and its own mining read. The reader refuses a count past <see cref="MaxCells"/>, a damage that is not finite or
/// negative and a face past <see cref="WoodDamage.NoFace"/> as <see cref="InvalidDataException"/>.
/// </summary>
public static class ChopDamageCodec
{
    /// <summary>The most cells one frame may carry (the join snapshot is cut there).</summary>
    public const int MaxCells = 32_768;

    /// <summary>One chopped cell as it travels.</summary>
    public readonly record struct Cell(int X, int Y, int Z, float Damage, int Face);

    public static void Write(PacketWriter writer, IReadOnlyList<Cell> cells)
    {
        var count = System.Math.Min(cells.Count, MaxCells);
        writer.Write(count);
        for (var i = 0; i < count; i++)
        {
            var cell = cells[i];
            writer.Write(cell.X);
            writer.Write(cell.Y);
            writer.Write(cell.Z);
            writer.Write(cell.Damage);
            writer.Write((byte)cell.Face);
        }
    }

    /// <summary>Every damaged cell of <paramref name="damage"/>, in the wire's shape.</summary>
    public static List<Cell> Snapshot(WoodDamage damage)
    {
        var cells = new List<Cell>();
        foreach (var (key, entry) in damage.Export())
        {
            CellKey.Unpack(key, out var x, out var y, out var z);
            cells.Add(new Cell(x, y, z, entry.Damage, entry.Face));
        }
        return cells;
    }

    /// <summary>Reads a frame's cells into <paramref name="into"/> (cleared first).</summary>
    public static void Read(PacketReader reader, List<Cell> into)
    {
        into.Clear();
        var count = reader.ReadInt();
        if (count < 0 || count > MaxCells)
            throw new InvalidDataException($"chop damage frame of {count} cells");
        for (var i = 0; i < count; i++)
        {
            var x = reader.ReadInt();
            var y = reader.ReadInt();
            var z = reader.ReadInt();
            var damage = reader.ReadFloat();
            if (!float.IsFinite(damage) || damage < 0f)
                throw new InvalidDataException("chop damage is not a finite non-negative number");
            var face = reader.ReadByte();
            if (face > WoodDamage.NoFace)
                throw new InvalidDataException($"chop damage face {face}");
            into.Add(new Cell(x, y, z, damage, face));
        }
    }
}
