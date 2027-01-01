using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Map.Waypoints;

namespace VoxelEngine.Saves.Waypoints;

/// <summary>The JSON of a world's waypoints: a list of name, color index, block and whether it is the death waypoint. Reading
/// takes what is there; <see cref="WaypointBook.Restore"/> drops what no waypoint can be. GL-free.</summary>
public static class WaypointSaveCodec
{
    /// <summary>The file in a world's save folder.</summary>
    public const string FileName = "waypoints.json";

    private sealed class Entry
    {
        public string? Name { get; set; }
        public byte Color { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public bool Death { get; set; }
    }

    public static byte[] ToBytes(IReadOnlyList<Waypoint> waypoints) =>
        JsonSerializer.SerializeToUtf8Bytes(waypoints.Select(w => new Entry
        {
            Name = w.Name, Color = w.Color, X = w.X, Y = w.Y, Z = w.Z, Death = w.IsDeath,
        }).ToArray(), PlayerSaveCodec.Options);

    /// <summary>The saved waypoints (their ids are the book's to give), or null for no file or one that is not this JSON
    /// (<paramref name="rejected"/>, warned).</summary>
    public static IReadOnlyList<Waypoint>? TryParse(byte[]? bytes, out bool rejected)
    {
        rejected = false;
        if (bytes == null) return null;
        try
        {
            return JsonSerializer.Deserialize<Entry?[]>(bytes, PlayerSaveCodec.Options)?.OfType<Entry>()
                .Select(e => new Waypoint(0, e.Name ?? "", e.Color, e.X, e.Y, e.Z, e.Death)).ToArray();
        }
        catch (JsonException e)
        {
            rejected = true;
            Log.Warn($"Waypoints: ignoring an unreadable file ({e.Message})");
            return null;
        }
    }
}
