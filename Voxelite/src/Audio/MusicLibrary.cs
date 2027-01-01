using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace VoxelEngine.Audio;

/// <summary>One music track: its .mp3 and how long its loop is.</summary>
/// <param name="LoopSeconds">The length of the loop. The file plays it once and runs on past its end for longer than
/// <see cref="AudioConfig.MusicLoopLeadSeconds"/>.</param>
public sealed record MusicTrack(string Path, double LoopSeconds);

/// <summary>
/// The music under <c>assets/sfx/music</c>: each track is <c>&lt;name&gt;.mp3</c> with its loop's length in
/// <c>tracks.json</c>, both written by <c>tools/sfx-patches/render.py</c>. An entity names its track (<c>music</c>).
/// </summary>
internal static class MusicLibrary
{
    private sealed record Entry(double LoopMs);

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The tracks of <paramref name="sfxRoot"/> by name; none without a manifest. One whose file is missing or
    /// whose loop has no length is left out with a warning.</summary>
    internal static IReadOnlyDictionary<string, MusicTrack> Scan(string sfxRoot)
    {
        var tracks = new Dictionary<string, MusicTrack>();
        var folder = System.IO.Path.Combine(sfxRoot, AudioConfig.MusicFolder);
        var manifest = System.IO.Path.Combine(folder, AudioConfig.MusicManifest);
        if (!File.Exists(manifest)) return tracks;
        foreach (var (name, entry) in JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(manifest), Options) ?? [])
        {
            var path = System.IO.Path.Combine(folder, name + ".mp3");
            if (entry.LoopMs > 0 && File.Exists(path)) tracks[name] = new MusicTrack(path, entry.LoopMs / 1000);
            else Log.Warn($"Music '{name}' of '{manifest}' has no loop length or no .mp3; it is left out.");
        }
        return tracks;
    }
}
