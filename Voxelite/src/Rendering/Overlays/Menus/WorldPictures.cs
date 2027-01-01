using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Graphics;
using VoxelEngine.Saves;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The small picture of each world on the menu's lists: its own snapshot (<see cref="WorldBackdrop"/>), read and shrunk on a
/// worker the first time its row shows and uploaded here once it is ready. Built by <see cref="MenuRenderer"/>; render
/// thread only.
/// </summary>
internal sealed class WorldPictures(GL gl) : IDisposable
{
    // By folder and birth: a new world may take a deleted one's folder
    private readonly Dictionary<(string Directory, long Created), Entry> _entries = new();

    private sealed class Entry(Task<(byte[] Pixels, int Width, int Height)?> reading)
    {
        public Task<(byte[] Pixels, int Width, int Height)?>? Reading = reading;
        public uint Texture;
    }

    /// <summary>The texture of <paramref name="world"/>'s picture, or 0 while it loads and for a world that has none.</summary>
    internal uint Of(WorldInfo world)
    {
        var key = (world.Directory, world.CreatedUnixMs);
        if (!_entries.TryGetValue(key, out var entry))
        {
            var path = WorldBackdrop.PathFor(world);
            _entries[key] = entry = new Entry(Task.Run(() => Read(path)));
        }
        if (entry.Reading is not { IsCompleted: true } done) return entry.Texture;
        entry.Reading = null;
        if (done.Result is { } picture)
            entry.Texture = TextureLoader.UploadSmooth(gl, picture.Pixels, picture.Width, picture.Height);
        return entry.Texture;
    }

    private static (byte[] Pixels, int Width, int Height)? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            return BackdropImage.ForRow(image.Data, image.Width, image.Height);
        }
        catch (Exception e)
        {
            Log.Warn($"World picture '{path}' not loaded: {e.Message}");
            return null;
        }
    }

    /// <summary>Drops every picture, so each is read again when its row next shows (a world's snapshot was retaken).</summary>
    internal void Forget()
    {
        foreach (var entry in _entries.Values)
            if (entry.Texture != 0)
                gl.DeleteTexture(entry.Texture);
        _entries.Clear();
    }

    public void Dispose() => Forget();
}
