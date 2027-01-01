using System.IO;
using VoxelEngine.Map.Waypoints;

namespace VoxelEngine.Saves.Waypoints;

/// <summary>
/// Keeps a <see cref="WaypointBook"/> on this machine: a singleplayer world's in its save folder
/// (<see cref="WaypointSaveCodec.FileName"/>), a connected client's in a file beside the server map cache, named like it
/// (<see cref="ClientMapCache.FileNameFor"/>), so each server address and world has its own. A change is written the next
/// time <see cref="SaveIfChanged"/> runs, since a waypoint costs a click to make and nothing to write. Main thread only.
/// </summary>
internal sealed class WaypointKeeper(WaypointBook book, ChunkSaveStore? store)
{
    private string? _path;
    private int _savedVersion;

    /// <summary>Reads the save folder's waypoints; nothing without a store.</summary>
    internal void Load()
    {
        if (store == null) return;
        var saved = WaypointSaveCodec.TryParse(store.ReadFile(WaypointSaveCodec.FileName), out var rejected);
        if (rejected) store.MarkUnreadableFile(WaypointSaveCodec.FileName);
        if (saved != null) book.Restore(saved);
        _savedVersion = book.Version;
    }

    /// <summary>A connected client's: reads the waypoints kept beside <paramref name="mapPath"/>, the server's map cache
    /// file, and writes there from now on.</summary>
    internal void OpenBeside(string mapPath)
    {
        _path = PathBeside(mapPath);
        if (WaypointSaveCodec.TryParse(ClientMapCache.ReadBytes(_path), out _) is { } saved) book.Restore(saved);
        _savedVersion = book.Version;
    }

    /// <summary>A connected client's waypoints are written nowhere any more.</summary>
    internal void CloseFile() => _path = null;

    /// <summary>The waypoint file that goes with a server map cache file.</summary>
    internal static string PathBeside(string mapPath) => Path.ChangeExtension(mapPath, ".waypoints.json");

    /// <summary>Writes the waypoints when they changed since the last write or read.</summary>
    internal void SaveIfChanged()
    {
        if (book.Version == _savedVersion) return;
        if (store != null) store.EnqueueFile(WaypointSaveCodec.FileName, WaypointSaveCodec.ToBytes(book.Items));
        else if (_path != null) ClientMapCache.WriteBytes(_path, WaypointSaveCodec.ToBytes(book.Items));
        else return;
        _savedVersion = book.Version;
    }
}
