using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Chambers;

namespace VoxelEngine.Tests.WorldGen.Chambers;

/// <summary>
/// The finished terrain of a box of chunks round a chamber, generated the way the game does (lakes and cave life
/// included), with each chunk's chamber air beside it: what <see cref="ChamberCaves.Carve"/> opens in a solid chunk, so
/// a reader can tell a chamber cell from a noise cave's or a worm's. Cells outside the box read as stone.
/// </summary>
internal sealed class ChamberRegion
{
    private readonly Dictionary<(int X, int Y, int Z), Chunk> _chunks = new();
    private readonly Dictionary<(int X, int Y, int Z), bool[]> _open = new();

    /// <summary>The generated chunk span, inclusive, in chunk coordinates.</summary>
    public (int X, int Y, int Z) Min { get; }
    public (int X, int Y, int Z) Max { get; }

    public ChamberRegion((int X, int Y, int Z) min, (int X, int Y, int Z) max)
    {
        Min = min;
        Max = max;
        for (var cx = min.X; cx <= max.X; cx++)
        for (var cy = min.Y; cy <= max.Y; cy++)
        for (var cz = min.Z; cz <= max.Z; cz++)
        {
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            _chunks[(cx, cy, cz)] = chunk;
            _open[(cx, cy, cz)] = ChamberAir(cx, cy, cz);
        }
    }

    /// <summary>The chunks covering a chamber's box, at most <paramref name="cap"/> chunks across each way round its
    /// main floor center.</summary>
    public static ChamberRegion Around(ChamberSite site, int cap)
    {
        var b = site.Box;
        int cx0 = b.MinX >> Chunk.SizeShift, cx1 = b.MaxX >> Chunk.SizeShift;
        int cy0 = b.MinY >> Chunk.SizeShift, cy1 = b.MaxY >> Chunk.SizeShift;
        int cz0 = b.MinZ >> Chunk.SizeShift, cz1 = b.MaxZ >> Chunk.SizeShift;
        var mx = (int)MathF.Floor(site.Main.X) >> Chunk.SizeShift;
        var my = (int)MathF.Floor(site.Main.FloorY) >> Chunk.SizeShift;
        var mz = (int)MathF.Floor(site.Main.Z) >> Chunk.SizeShift;
        var half = cap / 2;
        return new ChamberRegion(
            (Math.Max(cx0, mx - half), Math.Max(cy0, my - 1), Math.Max(cz0, mz - half)),
            (Math.Min(cx1, mx + half), Math.Min(cy1, my + half), Math.Min(cz1, mz + half)));
    }

    /// <summary>The chamber sites within <paramref name="cellReach"/> site cells of the origin whose main floor lies in
    /// the band, the largest first.</summary>
    public static IEnumerable<ChamberSite> SitesIn(int top, int bottom, int cellReach)
    {
        var found = new List<ChamberSite>();
        var yTop = MathUtils.FloorToInt(top / (float)ChamberConfig.CellHeight);
        var yBottom = MathUtils.FloorToInt(bottom / (float)ChamberConfig.CellHeight);
        for (var cx = -cellReach; cx <= cellReach; cx++)
        for (var cz = -cellReach; cz <= cellReach; cz++)
        for (var cy = yBottom; cy <= yTop; cy++)
            if (ChamberSites.TryGetSite(cx, cy, cz, out var s) && s.Main.FloorY <= top && s.Main.FloorY > bottom)
                found.Add(s);
        found.Sort((a, b) => b.Main.Radius.CompareTo(a.Main.Radius));
        return found;
    }

    public IEnumerable<((int X, int Y, int Z) Key, Chunk Chunk)> Chunks()
    {
        foreach (var (k, c) in _chunks) yield return (k, c);
    }

    /// <summary>Whether world cell (x, y, z) lies inside the generated box.</summary>
    public bool Holds(int x, int y, int z)
    {
        int cx = x >> Chunk.SizeShift, cy = y >> Chunk.SizeShift, cz = z >> Chunk.SizeShift;
        return cx >= Min.X && cx <= Max.X && cy >= Min.Y && cy <= Max.Y && cz >= Min.Z && cz <= Max.Z;
    }

    public ushort At(int x, int y, int z) =>
        _chunks.TryGetValue((x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift), out var c)
            ? c.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)
            : StoneId;

    public byte StateAt(int x, int y, int z) =>
        _chunks.TryGetValue((x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift), out var c)
            ? c.GetLocalState(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)
            : (byte)0;

    /// <summary>Whether the chamber caves open world cell (x, y, z).</summary>
    public bool IsChamberAir(int x, int y, int z) =>
        _open.TryGetValue((x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift), out var o)
        && o[Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)];

    private static readonly ushort StoneId = ContentRegistry.RequireBlock("stone").Id;

    // The chamber air of one chunk: what the carve opens in a chunk of solid stone, read even while the chambers are
    // switched off (VOXEL_WORLDGEN_OFF), so a before run classifies the same cells
    private static bool[] ChamberAir(int cx, int cy, int cz)
    {
        var open = new bool[Chunk.BlockCount];
        var column = ColumnCache.Get(cx, cz);
        var blocks = new ushort[Chunk.BlockCount];
        Array.Fill(blocks, StoneId);
        ChamberCaves.Carve(blocks, column, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size, new ulong[Chunk.BlockCount / 64]);
        for (var i = 0; i < blocks.Length; i++) open[i] = blocks[i] == BlockType.Air;
        return open;
    }
}
