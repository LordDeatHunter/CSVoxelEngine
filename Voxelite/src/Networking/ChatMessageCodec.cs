using System.IO;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Networking;

/// <summary>
/// One <see cref="NetMessage.ChatMessage"/> on the wire, the only writer and reader of its fields:
/// <c>(byte kind, string sender, string text, string command)</c>, then <c>(int start, int length)</c> only when the
/// command is not empty, then <c>(bool waypoint)</c> and, when set, the waypoint (<see cref="WaypointNetCodec"/>). The
/// command and the span are the line's optional <see cref="ChatLink"/>; an empty command is a line with none. The kind,
/// sender and text are taken as they come; the link is bounds-checked, so a command the input could not hold or a span
/// outside the text is a malformed frame, and so is a waypoint that names none.
/// </summary>
public static class ChatMessageCodec
{
    public static void Write(PacketWriter writer, in ChatMessage message)
    {
        writer.Write((byte)message.Kind);
        writer.Write(message.Sender);
        writer.Write(message.Text);
        writer.Write(message.Link?.Command ?? "");
        if (message.Link is { } link)
        {
            writer.Write(link.Start);
            writer.Write(link.Length);
        }
        writer.Write(message.Waypoint.HasValue);
        if (message.Waypoint is { } waypoint) WaypointNetCodec.Write(writer, waypoint);
    }

    /// <summary>Reads one chat line; throws <see cref="InvalidDataException"/> on a link that does not fit it or a waypoint
    /// that is none.</summary>
    public static ChatMessage Read(PacketReader reader)
    {
        var kind = (ChatKind)reader.ReadByte();
        var sender = reader.ReadString();
        var text = reader.ReadString();
        var link = ReadLink(reader, text);
        if (!reader.ReadBool()) return new ChatMessage(kind, sender, text, link);
        if (!WaypointNetCodec.TryRead(reader, out var waypoint)) throw new InvalidDataException("chat line shares no valid waypoint");
        return new ChatMessage(kind, sender, text, link, waypoint);
    }

    private static ChatLink? ReadLink(PacketReader reader, string text)
    {
        var command = reader.ReadString();
        if (command.Length == 0) return null;
        if (command.Length > ChatView.MaxInputLength)
            throw new InvalidDataException($"chat link command of {command.Length} characters");
        var link = new ChatLink(reader.ReadInt(), reader.ReadInt(), command);
        if (!link.FitsIn(text))
            throw new InvalidDataException($"chat link {link.Start}+{link.Length} outside a line of {text.Length} characters");
        return link;
    }
}
