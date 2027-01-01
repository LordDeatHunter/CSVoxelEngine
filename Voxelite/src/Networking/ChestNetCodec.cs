using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using VoxelEngine.Config;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire forms of the chest messages (GL-free). A <see cref="NetMessage.ChestOpen"/> carries a <see cref="ChestTarget"/>
/// (a cart id and a mount's chest id, both 0 for a chest block, then the cell); a
/// <see cref="NetMessage.ChestMove"/> a <see cref="ChestMove"/> (the reader refuses an unknown kind, and reads a negative
/// count as 0, everything); a <see cref="NetMessage.ChestContents"/> answer is either "closed" or the open chest's
/// target and contents, the contents as the same JSON shape a saved chest uses (<see cref="StationSaveData.ChestData"/>), so item names and
/// every tool or gear component survive the trip.
/// </summary>
public static class ChestNetCodec
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Writes a <see cref="NetMessage.ChestOpen"/> body: the chest to open.</summary>
    public static void WriteOpen(PacketWriter writer, ChestTarget target) => WriteTarget(writer, target);

    /// <summary>Reads the chest a <see cref="NetMessage.ChestOpen"/> names; a negative cart or mount id is a malformed frame.</summary>
    public static ChestTarget ReadOpen(PacketReader reader) => ReadTarget(reader);

    private static void WriteTarget(PacketWriter writer, ChestTarget target)
    {
        writer.Write(target.CartId);
        writer.Write(target.MountId);
        writer.Write(target.X);
        writer.Write(target.Y);
        writer.Write(target.Z);
    }

    private static ChestTarget ReadTarget(PacketReader reader)
    {
        var cartId = reader.ReadInt();
        if (cartId < 0) throw new InvalidDataException($"chest target names cart {cartId}");
        var mountId = reader.ReadInt();
        if (mountId < 0) throw new InvalidDataException($"chest target names mount {mountId}");
        return new ChestTarget(reader.ReadInt(), reader.ReadInt(), reader.ReadInt(), cartId, mountId);
    }

    /// <summary>Writes a <see cref="NetMessage.ChestMove"/> body.</summary>
    public static void WriteMove(PacketWriter writer, in ChestMove move)
    {
        writer.Write((byte)move.Kind);
        writer.Write(move.Slot);
        // A deposited stack names a content id; an instance id is the server's own number
        if (NamesContent(move.Kind)) writer.WriteId((ushort)move.Id);
        else writer.Write(move.Id);
        writer.Write(move.Count);
    }

    // Whether a move's id is a content id, which the wire maps, rather than an instance id or a hotbar slot
    private static bool NamesContent(ChestMoveKind kind) => kind is ChestMoveKind.DepositStack or ChestMoveKind.CreativeDeposit;

    /// <summary>Reads a <see cref="NetMessage.ChestMove"/>; an unknown kind is a malformed frame.</summary>
    public static ChestMove ReadMove(PacketReader reader)
    {
        var kind = (ChestMoveKind)reader.ReadByte();
        if (!System.Enum.IsDefined(kind)) throw new InvalidDataException($"unknown chest move {(byte)kind}");
        var slot = reader.ReadInt();
        var id = NamesContent(kind) ? reader.ReadId() : reader.ReadInt();
        var count = reader.ReadInt();
        // A count is only ever cut down by what is there (a slot, the player's pool, the room on the other side), which
        // the move's own rules judge; a deposit from a pool may ask for more than one chest stack
        return new ChestMove(kind, slot, id, System.Math.Max(0, count));
    }

    /// <summary>Writes a <see cref="NetMessage.ChestFilterMatches"/> body: how many cells, then each.</summary>
    public static void WriteMatches(PacketWriter writer, IReadOnlyCollection<(int X, int Y, int Z)> cells)
    {
        writer.Write(cells.Count);
        foreach (var (x, y, z) in cells) StationNetCodec.WriteCell(writer, x, y, z);
    }

    /// <summary>Reads the cells <see cref="WriteMatches"/> wrote; a count outside 0..<see cref="ChestConfig.MaxChests"/> is
    /// a malformed frame.</summary>
    public static HashSet<(int X, int Y, int Z)> ReadMatches(PacketReader reader)
    {
        var count = reader.ReadInt();
        if (count is < 0 or > ChestConfig.MaxChests) throw new InvalidDataException($"chest filter with {count} matches");
        var cells = new HashSet<(int X, int Y, int Z)>(count);
        for (var i = 0; i < count; i++) cells.Add(StationNetCodec.ReadCell(reader));
        return cells;
    }

    /// <summary>Writes the answer that says no chest is open for this player (refused, out of reach, or gone).</summary>
    public static void WriteClosed(PacketWriter writer) => writer.Write(false);

    /// <summary>Writes the open chest with its contents.</summary>
    public static void WriteOpenContents(PacketWriter writer, ChestTarget target, ChestState chest)
    {
        writer.Write(true);
        WriteTarget(writer, target);
        writer.WriteBytes(JsonSerializer.SerializeToUtf8Bytes(ChestSaveCodec.Export(target.X, target.Y, target.Z, chest), Options));
    }

    /// <summary>
    /// Reads a <see cref="NetMessage.ChestContents"/>: null for the closed answer, else the target and the contents.
    /// Content this run does not know is dropped (and logged by the save codec), a malformed one is refused.
    /// </summary>
    public static (ChestTarget Target, ChestState Contents)? ReadContents(PacketReader reader)
    {
        if (!reader.ReadBool()) return null;
        var target = ReadTarget(reader);
        var data = JsonSerializer.Deserialize<StationSaveData.ChestData>(reader.ReadBytes(), Options)
            ?? throw new InvalidDataException("chest contents is empty");
        if (!StationSaveCodec.TryCell(data.Cell, out _)) throw new InvalidDataException("chest contents has no cell");
        var dropped = new List<string>();
        var contents = ChestSaveCodec.Import(data, dropped) ?? throw new InvalidDataException("chest contents is unreadable");
        return (target, contents);
    }
}
