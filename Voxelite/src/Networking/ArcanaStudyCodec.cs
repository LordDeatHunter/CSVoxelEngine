using System.IO;
using System.Text.Json;
using VoxelEngine.Saves;

namespace VoxelEngine.Networking;

/// <summary>
/// The wire forms of the Codex Arcana's two messages, GL-free. <see cref="NetMessage.ArcanaStudy"/> is the same JSON shape
/// <see cref="ArcanaSaveData"/> has in <c>player.json</c> (things, aspects and spells by name and key, never by index),
/// which the client imports into its mirror study. <see cref="NetMessage.ArcanaRename"/> is a spell's canonical key and
/// the name asked for; an overlong key or name is a malformed frame, and a name the study refuses is simply refused.
/// </summary>
public static class ArcanaStudyCodec
{
    /// <summary>Longest spell key and name a rename may carry: far past any circle's text form.</summary>
    public const int MaxKeyLength = 256;
    public const int MaxNameLength = 128;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static byte[] Encode(ArcanaSaveData data) => JsonSerializer.SerializeToUtf8Bytes(data, Options);

    public static ArcanaSaveData Decode(byte[] payload) =>
        JsonSerializer.Deserialize<ArcanaSaveData>(payload, Options) ?? new ArcanaSaveData();

    /// <summary>Writes an <see cref="NetMessage.ArcanaRename"/> body.</summary>
    public static void WriteRename(PacketWriter writer, string key, string name)
    {
        writer.Write(key);
        writer.Write(name);
    }

    /// <summary>Reads an <see cref="NetMessage.ArcanaRename"/>.</summary>
    public static (string Key, string Name) ReadRename(PacketReader reader)
    {
        var key = reader.ReadString();
        var name = reader.ReadString();
        if (key.Length > MaxKeyLength || name.Length > MaxNameLength)
            throw new InvalidDataException($"spell rename of {key.Length}/{name.Length} characters");
        return (key, name);
    }
}
