using System.Collections.Generic;
using System.IO;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.BlockDamage"/> frame, the only writer and reader of its fields: <c>(int count)</c>, then per
/// cell <c>(int x, int y, int z, float damage, byte face, float hit, bool wood)</c>, a damage of 0 clearing the cell. The
/// server sends every damaged cell on join and each change after; the client stores them in its <see cref="WoodDamage"/>
/// (natural wood) or <see cref="BlockWear"/> (every other block), which it draws and its own mining counts on from. The
/// reader refuses a count past <see cref="MaxCells"/>, a damage or hit that is not finite or
/// negative and a face past <see cref="WoodDamage.NoFace"/> as <see cref="InvalidDataException"/>.
/// </summary>
public static class BlockDamageCodec
{
    /// <summary>The most cells one frame may carry (the join snapshot is cut there).</summary>
    public const int MaxCells = 32_768;

    /// <summary>One damaged cell as it travels: what it took in all, the side face of a trunk's bite, what the hit that
    /// caused the frame dealt (0 for none: a break that ended, a join) and whether it is a natural tree's wood.</summary>
    public readonly record struct Cell(int X, int Y, int Z, float Damage, int Face, float Hit = 0f, bool Wood = false);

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
            writer.Write(cell.Hit);
            writer.Write(cell.Wood);
        }
    }

    /// <summary>Every damaged cell of the world, in the wire's shape.</summary>
    public static List<Cell> Snapshot(ChunkManager chunks)
    {
        var cells = new List<Cell>();
        foreach (var worn in chunks.Wear.Blocks)
            cells.Add(new Cell(worn.X, worn.Y, worn.Z, worn.Damage, WoodDamage.NoFace));
        foreach (var (key, entry) in chunks.ChopDamage.Export())
        {
            CellKey.Unpack(key, out var x, out var y, out var z);
            cells.Add(new Cell(x, y, z, entry.Damage, entry.Face, Wood: true));
        }
        return cells;
    }

    /// <summary>Reads a frame's cells into <paramref name="into"/> (cleared first).</summary>
    public static void Read(PacketReader reader, List<Cell> into)
    {
        into.Clear();
        var count = reader.ReadInt();
        if (count < 0 || count > MaxCells)
            throw new InvalidDataException($"block damage frame of {count} cells");
        for (var i = 0; i < count; i++)
        {
            var x = reader.ReadInt();
            var y = reader.ReadInt();
            var z = reader.ReadInt();
            var damage = reader.ReadFloat();
            if (!float.IsFinite(damage) || damage < 0f)
                throw new InvalidDataException("block damage is not a finite non-negative number");
            var face = reader.ReadByte();
            if (face > WoodDamage.NoFace)
                throw new InvalidDataException($"block damage face {face}");
            var hit = reader.ReadFloat();
            if (!float.IsFinite(hit) || hit < 0f)
                throw new InvalidDataException("block damage hit is not a finite non-negative number");
            into.Add(new Cell(x, y, z, damage, face, hit, reader.ReadBool()));
        }
    }
}
