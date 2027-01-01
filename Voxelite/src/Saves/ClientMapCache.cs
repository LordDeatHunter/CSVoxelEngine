using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using VoxelEngine.Map;
using VoxelEngine.Networking;

namespace VoxelEngine.Saves;

/// <summary>
/// A connected client's explored map, kept between sessions on this machine: a client world has no save store, so its
/// map (the <see cref="MapSaveCodec"/> bytes a singleplayer world writes) lives in one file per server and world under
/// <see cref="DefaultRoot"/>, named by a hash of the server's address and the world's name and seed
/// (<see cref="FileNameFor"/>), so reconnecting to the same world brings it back while another world on the same address,
/// or the same world name on another server, starts blank. Writes go through a temporary file, so a crash mid-write keeps
/// the previous map. GL-free.
/// </summary>
public static class ClientMapCache
{
    /// <summary>Where the cached maps live (outside the repo and every world folder).</summary>
    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CSVoxelEngine", "server-maps");

    /// <summary>The cache file of a world on a server: a hash of the address (host case-folded) and the world's name and seed.</summary>
    public static string FileNameFor(ServerAddress address, string worldName, int seed)
    {
        var key = $"{address.Host.ToLowerInvariant()}:{address.Port}\n{worldName}\n{seed}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hash, 0, 16).ToLowerInvariant() + ".map";
    }

    /// <summary>The full path of <see cref="FileNameFor"/> under <paramref name="root"/> (default <see cref="DefaultRoot"/>).</summary>
    public static string PathFor(ServerAddress address, string worldName, int seed, string? root = null) =>
        Path.Combine(root ?? DefaultRoot, FileNameFor(address, worldName, seed));

    /// <summary>The cached tiles at <paramref name="path"/>, or null when there is none or it cannot be read (warned).</summary>
    public static IReadOnlyList<(MapLayer Layer, MapTile Tile)>? Read(string path) =>
        ReadBytes(path) is { } bytes ? MapSaveCodec.TryParse(bytes) : null;

    /// <summary>Writes <paramref name="tiles"/> to <paramref name="path"/> (<see cref="WriteBytes"/>).</summary>
    public static void Write(string path, IReadOnlyList<(MapLayer Layer, MapTile Tile)> tiles) =>
        WriteBytes(path, MapSaveCodec.ToBytes(tiles));

    /// <summary>The bytes of a file kept for a server, or null when there is none or it cannot be read (warned).</summary>
    internal static byte[]? ReadBytes(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Server cache: could not read {path} ({e.Message})");
            return null;
        }
    }

    /// <summary>Writes a file kept for a server through a temporary file; a failure is warned and keeps the previous
    /// file.</summary>
    internal static void WriteBytes(string path, byte[] bytes)
    {
        var temp = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Server cache: could not write {path} ({e.Message})");
        }
    }

}
