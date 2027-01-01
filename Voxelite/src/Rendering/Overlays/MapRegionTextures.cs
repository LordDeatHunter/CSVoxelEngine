using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using VoxelEngine.Map;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The map's GL textures: one per region of <see cref="RegionChunks"/> x <see cref="RegionChunks"/> chunk columns of
/// a picture (<see cref="MapReveal"/>: the current layer's, and while the layer changes those it takes over from), a
/// single-slice RGBA8 array texture (the ui shader samples arrays) of one texel per block with nearest filtering and no
/// mips. Each is a view of one slice of a block of <see cref="BlockSlices"/>, the first block
/// made at load: a texture created in flight stalled the driver for 12 ms now and then (PERF.md F70). A region takes a
/// slice the first time a map draws it, filled in one upload from every tile the <see cref="MapTracker"/> holds there;
/// afterwards each rescanned tile is copied in by <see cref="Sync"/>. A region with no tile takes none and is
/// remembered as empty until a tile lands in it. Only the current layer's picture gains regions and tiles; one left behind
/// stays as it was, in world space, and hands its textures back when the reveal drops it. Past <see cref="MaxRegions"/> the
/// least recently drawn go first. Render thread only.
/// </summary>
internal sealed class MapRegionTextures : IDisposable
{
    private const int RegionShift = 3;
    public const int RegionChunks = 1 << RegionShift;
    public const int RegionBlocks = RegionChunks * MapTile.Size;
    private const int MaxRegions = 384;
    private const int BlockSlices = 64;

    private sealed class Region
    {
        public uint Texture;
        public long LastDrawn;
    }

    private readonly GL _gl;
    private readonly List<uint> _blocks = [];
    private readonly List<uint> _views = [];
    // The views no region holds
    private readonly Stack<uint> _free = new();
    private readonly Dictionary<(int Picture, int X, int Z), Region> _regions = new();
    // The current picture's regions with no tile
    private readonly HashSet<(int X, int Z)> _empty = [];
    private readonly List<(int Picture, int X, int Z)> _evict = [];
    // A new region's texels, put together here so the texture is made with one upload. Each texel packs R
    // in its low byte, so the uints are the RGBA bytes in order on a little-endian CPU
    private readonly uint[] _texels = new uint[RegionBlocks * RegionBlocks];
    private MapTracker? _tracker;
    private int _revealVersion;
    private long _frame;

    public MapRegionTextures(GL gl)
    {
        _gl = gl;
        AddBlock();
    }

    /// <summary>The region holding chunk column (chunkX, chunkZ).</summary>
    public static (int X, int Z) RegionOf(int chunkX, int chunkZ) =>
        (chunkX >> RegionShift, chunkZ >> RegionShift);

    /// <summary>Takes the frame's rescanned tiles (call once a frame, after <see cref="MapTracker.Update"/>). A new
    /// tracker (another world) hands every texture back, a dropped picture its own.</summary>
    public void Sync(MapTracker tracker)
    {
        _frame++;
        var reveal = tracker.Reveal;
        if (!ReferenceEquals(_tracker, tracker) || _revealVersion != reveal.Version)
        {
            Release(ReferenceEquals(_tracker, tracker) ? reveal : null);
            _tracker = tracker;
            _revealVersion = reveal.Version;
        }
        foreach (var tile in tracker.Changed)
        {
            var (x, z) = RegionOf(tile.ChunkX, tile.ChunkZ);
            _empty.Remove((x, z));
            if (_regions.TryGetValue((reveal.CurrentId, x, z), out var region))
                UploadTile(region.Texture, tile);
        }
    }

    /// <summary>The texture of region (regionX, regionZ) of a picture (<see cref="MapReveal.IdOf"/>), for the current one
    /// taken and filled on first use; 0 when there is no tile there.</summary>
    public uint TextureFor(int picture, int regionX, int regionZ, MapTracker tracker)
    {
        var key = (picture, regionX, regionZ);
        if (_regions.TryGetValue(key, out var region))
        {
            region.LastDrawn = _frame;
            return region.Texture;
        }
        if (picture != tracker.Reveal.CurrentId || _empty.Contains((regionX, regionZ))) return 0;

        var any = false;
        for (var dz = 0; dz < RegionChunks; dz++)
        for (var dx = 0; dx < RegionChunks; dx++)
        {
            if (!tracker.TryGetTile(regionX * RegionChunks + dx, regionZ * RegionChunks + dz, out var tile)) continue;
            if (!any) Array.Clear(_texels);
            any = true;
            for (var row = 0; row < MapTile.Size; row++)
                tile.Texels.AsSpan(row * MapTile.Size, MapTile.Size)
                    .CopyTo(_texels.AsSpan((dz * MapTile.Size + row) * RegionBlocks + dx * MapTile.Size));
        }
        if (!any)
        {
            _empty.Add((regionX, regionZ));
            return 0;
        }
        if (_regions.Count >= MaxRegions) EvictOldest();
        if (_free.Count == 0) AddBlock();
        var texture = _free.Pop();
        Upload(texture, 0, 0, RegionBlocks, _texels);
        _regions[key] = new Region { Texture = texture, LastDrawn = _frame };
        return texture;
    }

    // A block of slices more: its storage, and a view of each slice for a region to take
    private void AddBlock()
    {
        var storage = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2DArray, storage);
        _gl.TexStorage3D(TextureTarget.Texture2DArray, 1, SizedInternalFormat.Rgba8, RegionBlocks, RegionBlocks, BlockSlices);
        _blocks.Add(storage);
        for (var slice = 0u; slice < BlockSlices; slice++)
        {
            var view = _gl.GenTexture();
            _gl.TextureView(view, TextureTarget.Texture2DArray, storage, SizedInternalFormat.Rgba8, 0, 1, slice, 1);
            _gl.BindTexture(TextureTarget.Texture2DArray, view);
            _gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
            _gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
            _gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
            _gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
            _views.Add(view);
            _free.Push(view);
        }
        _gl.BindTexture(TextureTarget.Texture2DArray, 0);
    }

    private void UploadTile(uint texture, MapTile tile) =>
        Upload(texture, (tile.ChunkX & (RegionChunks - 1)) * MapTile.Size, (tile.ChunkZ & (RegionChunks - 1)) * MapTile.Size,
            MapTile.Size, tile.Texels);

    // Copies a square of texels into a region's texture at (x, y)
    private unsafe void Upload(uint texture, int x, int y, int size, uint[] texels)
    {
        _gl.BindTexture(TextureTarget.Texture2DArray, texture);
        fixed (uint* pixels = texels)
            _gl.TexSubImage3D(TextureTarget.Texture2DArray, 0, x, y, 0, (uint)size, (uint)size, 1u,
                PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
        _gl.BindTexture(TextureTarget.Texture2DArray, 0);
    }

    private void EvictOldest()
    {
        _evict.Clear();
        foreach (var (key, region) in _regions)
            if (region.LastDrawn < _frame) _evict.Add(key);
        _evict.Sort((a, b) => _regions[a].LastDrawn.CompareTo(_regions[b].LastDrawn));
        var drop = Math.Max(1, _evict.Count / 4);
        for (var i = 0; i < drop && i < _evict.Count; i++)
        {
            _free.Push(_regions[_evict[i]].Texture);
            _regions.Remove(_evict[i]);
        }
    }

    // Hands back the textures of every picture the reveal no longer holds (all of them for null). Removing from a
    // dictionary while walking it is allowed
    private void Release(MapReveal? kept)
    {
        foreach (var (key, region) in _regions)
        {
            if (kept?.Holds(key.Picture) == true) continue;
            _free.Push(region.Texture);
            _regions.Remove(key);
        }
        _empty.Clear();
    }

    public void Dispose()
    {
        foreach (var view in _views) _gl.DeleteTexture(view);
        foreach (var block in _blocks) _gl.DeleteTexture(block);
    }
}
