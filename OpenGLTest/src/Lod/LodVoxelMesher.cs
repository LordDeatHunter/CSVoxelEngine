using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Map;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Lod;

/// <summary>
/// Meshes one far-LOD region from the real-block cells in the <see cref="LodCellStore"/> (plans/LOD.md): every cell
/// of the region's level is a block <see cref="LodChunkCells.CellBlocks"/> wide wearing its representative block's
/// tiles, one tile per cell, so a far ash wall reads as a giant ash block. Faces between occluding cells are culled;
/// faces on the region's border are always kept, so neighboring regions, levels and hidden pieces never leave a crack.
/// Same-key faces merge within each chunk volume (the texture repeats per cell), corners carry cell-scale AO, a face
/// with open sky in front of it gets full sun, leaves fill their holes (alpha 253) and fluids are top sheets at their
/// real surface (alpha 254). The output is grouped per chunk volume (<see cref="LodGroup"/>) so a pass can skip any
/// chunk-sized piece. Vertices are region-local in X/Z and absolute in Y. CPU only; safe on any thread.
/// </summary>
internal static class LodVoxelMesher
{
    // The grid's stand-in for "under the scanned band": solid, so the band's bottom faces are never drawn
    private const ushort Below = ushort.MaxValue;
    private const int TopFace = 4;

    // What a cell is to its neighbors' faces, resolved once per build (KindOfId)
    private const byte Clear = 0, Opaque = 1, SeeThrough = 2, Fluid = 3, Unseen = 4;

    [ThreadStatic] private static ushort[]? t_grid;
    [ThreadStatic] private static byte[]? t_kind;
    [ThreadStatic] private static byte[]? t_tops;
    [ThreadStatic] private static int[]? t_skyTop;
    [ThreadStatic] private static uint[]? t_mask;

    /// <summary>
    /// The mesh of region (<paramref name="level"/>, <paramref name="rx"/>, <paramref name="rz"/>), or null while a
    /// column it covers has no record yet. Lists are rented from <paramref name="buffers"/> when given.
    /// </summary>
    internal static LodMeshData? Build(int level, int rx, int rz, LodCellStore store, IWorldSource source,
        MeshBufferPool? buffers = null)
    {
        var spec = LodRegion.Levels[level];
        var span = spec.RegionBlocks / Chunk.Size;
        var baseCx = rx * span;
        var baseCz = rz * span;
        var records = new LodColumnRecord[span * span];
        int cyLo = int.MaxValue, cyHi = int.MinValue;
        for (var ci = 0; ci < span; ci++)
        for (var cj = 0; cj < span; cj++)
        {
            if (!store.TryGet(baseCx + ci, baseCz + cj, out var record)) return null;
            records[ci * span + cj] = record;
            if (!record.TryGetFilledRange(out var lo, out var hi)) continue;
            cyLo = Math.Min(cyLo, lo);
            cyHi = Math.Max(cyHi, hi);
        }

        var mesh = new Builder(level, rx, rz, span, buffers);
        if (cyHi < cyLo) return mesh.Finish();
        mesh.Fill(records, cyLo, cyHi, source, baseCx, baseCz);
        // Columns in Z order (see LodGroup), chunks bottom up
        for (var m = 0; m < span * span; m++)
        {
            var (ci, cj) = ColumnOfZOrder(m);
            for (var cy = cyLo; cy <= cyHi; cy++)
                if (records[ci * span + cj].Get(cy) != null)
                    mesh.EmitGroup(ci, cj, cy);
        }

        return mesh.Finish();
    }

    /// <summary>The column (ci, cj) at position <paramref name="m"/> of the Z-order walk: ci from the even bits, cj
    /// from the odd ones.</summary>
    internal static (int Ci, int Cj) ColumnOfZOrder(int m)
    {
        int ci = 0, cj = 0;
        for (var bit = 0; bit < 8; bit++)
        {
            ci |= (m >> (2 * bit) & 1) << bit;
            cj |= (m >> (2 * bit + 1) & 1) << bit;
        }

        return (ci, cj);
    }

    private sealed class Builder
    {
        private readonly int _level, _rx, _rz, _span, _side, _cell;
        private readonly List<Vertex> _vertices, _waterVertices;
        private readonly List<ushort> _indices, _waterIndices;
        private readonly List<LodGroup> _groups = [];
        private int _n, _ny, _cyLo;
        private ushort[] _grid = [];
        private byte[] _kind = [];
        private byte[] _tops = [];
        private int[] _skyTop = [];
        private Vector3[] _grassTint = [], _foliageTint = [];
        private float _yMin = float.MaxValue, _yMax = float.MinValue;
        private bool _full;

        internal Builder(int level, int rx, int rz, int span, MeshBufferPool? buffers)
        {
            _level = level;
            _rx = rx;
            _rz = rz;
            _span = span;
            _side = LodChunkCells.Side(level);
            _cell = LodChunkCells.CellBlocks(level);
            _vertices = buffers?.RentVertices() ?? new List<Vertex>(LodRegion.MeshVertexCapacity);
            _indices = buffers?.RentIndices() ?? new List<ushort>(LodRegion.MeshIndexCapacity);
            _waterVertices = buffers?.RentTranslucentVertices() ?? new List<Vertex>(LodRegion.WaterVertexCapacity);
            _waterIndices = buffers?.RentTranslucentIndices() ?? new List<ushort>(LodRegion.WaterIndexCapacity);
        }

        internal LodMeshData Finish() => new(_level, _rx, _rz, _vertices, _indices, _waterVertices, _waterIndices,
            _yMin == float.MaxValue ? 0f : _yMin, _yMax == float.MinValue ? 0f : _yMax, _groups.ToArray());

        private int Index(int x, int y, int z) => (x * _ny + y) * _n + z;

        internal void Fill(LodColumnRecord[] records, int cyLo, int cyHi, IWorldSource source, int baseCx, int baseCz)
        {
            _cyLo = cyLo;
            _n = _span * _side;
            _ny = (cyHi - cyLo + 1) * _side;
            var count = _n * _ny * _n;
            _grid = t_grid is { } g && g.Length >= count ? g : t_grid = new ushort[count];
            _kind = t_kind is { } k && k.Length >= count ? k : t_kind = new byte[count];
            _tops = t_tops is { } t && t.Length >= count ? t : t_tops = new byte[count];
            _skyTop = t_skyTop is { } s && s.Length >= _n * _n ? s : t_skyTop = new int[_n * _n];

            for (var ci = 0; ci < _span; ci++)
            for (var cj = 0; cj < _span; cj++)
            for (var cy = cyLo; cy <= cyHi; cy++)
            {
                var record = records[ci * _span + cj];
                var cells = record.Get(cy);
                // Under the column's scanned band is ground nobody sees: solid, so nothing faces it
                var unscanned = cy < record.CyMin ? Below : (ushort)0;
                for (var x = 0; x < _side; x++)
                for (var y = 0; y < _side; y++)
                for (var z = 0; z < _side; z++)
                {
                    var i = Index(ci * _side + x, (cy - cyLo) * _side + y, cj * _side + z);
                    var id = cells?.Get(_level, x, y, z) ?? unscanned;
                    _grid[i] = id;
                    _kind[i] = KindOfId(id);
                    _tops[i] = (byte)(cells?.FluidTop(_level, x, y, z) ?? 0);
                }
            }

            // The highest occluding cell of every cell column, for the coarse sky term
            for (var x = 0; x < _n; x++)
            for (var z = 0; z < _n; z++)
            {
                var top = -1;
                for (var y = _ny - 1; y >= 0 && top < 0; y--)
                    if (Occludes(_kind[Index(x, y, z)])) top = y;
                _skyTop[x * _n + z] = top;
            }

            FillTintLattice(source, baseCx, baseCz);
        }

        // One tint per chunk-column corner, exactly as the chunk mesher's field (and the old far LOD) sampled them
        private void FillTintLattice(IWorldSource source, int baseCx, int baseCz)
        {
            var lattice = _span + 1;
            _grassTint = new Vector3[lattice * lattice];
            _foliageTint = new Vector3[lattice * lattice];
            for (var li = 0; li < lattice; li++)
            for (var lj = 0; lj < lattice; lj++)
            {
                var k = li * lattice + lj;
                if (source.Supplies(baseCx + li, baseCz + lj))
                {
                    var column = source.GetColumn(baseCx + li, baseCz + lj);
                    BiomeTint.TintsFromClimate(column.CornerWarmth, column.CornerWetness, out _grassTint[k],
                        out _foliageTint[k]);
                }
                else
                {
                    BiomeTint.LatticeTints(baseCx + li, baseCz + lj, out _grassTint[k], out _foliageTint[k]);
                }
            }
        }

        private static byte KindOfId(ushort id)
        {
            if (id == Below) return Unseen;
            if (id == 0) return Clear;
            return MapColors.KindOf(id) switch
            {
                MapCellKind.Solid => BlockType.ById[id] is { Translucent: false } ? Opaque : SeeThrough,
                MapCellKind.Fluid => Fluid,
                _ => Clear,
            };
        }

        // Outside the region reads as open air (its border faces stay), under the grid as unseen ground
        private byte KindAt(int x, int y, int z)
        {
            if (y < 0) return Unseen;
            if (x < 0 || z < 0 || x >= _n || z >= _n || y >= _ny) return Clear;
            return _kind[Index(x, y, z)];
        }

        private ushort IdAt(int x, int y, int z) =>
            x < 0 || y < 0 || z < 0 || x >= _n || z >= _n || y >= _ny ? (ushort)0 : _grid[Index(x, y, z)];

        private static bool Occludes(byte kind) => kind is Opaque or Unseen;

        // Whether the open cell in front of a face (x, y, z) has nothing occluding above it
        private bool SkyOpen(int x, int y, int z)
        {
            if (x < 0 || z < 0 || x >= _n || z >= _n) return true;
            return y > _skyTop[x * _n + z];
        }

        internal void EmitGroup(int ci, int cj, int cy)
        {
            var opaqueFirst = _indices.Count;
            var waterFirst = _waterIndices.Count;
            var x0 = ci * _side;
            var y0 = (cy - _cyLo) * _side;
            var z0 = cj * _side;
            for (var face = 0; face < 6; face++)
                EmitFaces(face, x0, y0, z0, water: false);
            EmitFaces(TopFace, x0, y0, z0, water: true);

            var opaqueCount = _indices.Count - opaqueFirst;
            var waterCount = _waterIndices.Count - waterFirst;
            if (opaqueCount > 0 || waterCount > 0)
                _groups.Add(new LodGroup((byte)ci, (byte)cj, (short)cy, opaqueFirst, opaqueCount, waterFirst, waterCount));
        }

        // Axes of a face: its normal axis (0 x, 1 y, 2 z) and the two in-plane axes (u, v)
        private static (int n, int u, int v) Axes(int face) => face switch
        {
            0 or 1 => (2, 0, 1),
            2 or 3 => (0, 2, 1),
            _ => (1, 0, 2),
        };

        private void EmitFaces(int face, int x0, int y0, int z0, bool water)
        {
            var (na, ua, va) = Axes(face);
            var side = _side;
            var mask = t_mask is { } m && m.Length >= side * side ? m : t_mask = new uint[64];
            Span<int> origin = [x0, y0, z0];
            Span<int> p = stackalloc int[3];
            for (var layer = 0; layer < side; layer++)
            {
                for (var u = 0; u < side; u++)
                for (var v = 0; v < side; v++)
                {
                    p[na] = origin[na] + layer;
                    p[ua] = origin[ua] + u;
                    p[va] = origin[va] + v;
                    mask[u * side + v] = water ? WaterKey(p[0], p[1], p[2]) : FaceKey(face, p[0], p[1], p[2]);
                }

                for (var u = 0; u < side; u++)
                for (var v = 0; v < side; v++)
                {
                    var key = mask[u * side + v];
                    if (key == 0) continue;
                    // Only fully open (unshaded) faces merge; an occluded corner keeps its own quad
                    var merges = water || (key >> 16 & 0xFF) == 0xFF;
                    var w = 1;
                    while (merges && u + w < side && mask[(u + w) * side + v] == key) w++;
                    var h = 1;
                    while (merges && v + h < side && RowMatches(mask, side, u, w, v + h, key)) h++;
                    for (var a = 0; a < w; a++)
                    for (var b = 0; b < h; b++)
                        mask[(u + a) * side + v + b] = 0;

                    p[na] = origin[na] + layer;
                    p[ua] = origin[ua] + u;
                    p[va] = origin[va] + v;
                    Span<int> size = [1, 1, 1];
                    size[ua] = w;
                    size[va] = h;
                    if (water) EmitWater(p[0], p[1], p[2], size[0], size[2], key);
                    else EmitFace(face, p[0], p[1], p[2], size, key);
                }
            }
        }

        private static bool RowMatches(uint[] mask, int side, int u, int w, int v, uint key)
        {
            for (var a = 0; a < w; a++)
                if (mask[(u + a) * side + v] != key) return false;
            return true;
        }

        // 0 when the cell shows no face this way; else the block id, the four corners' AO (2 bits each) and the sun bit
        private uint FaceKey(int face, int x, int y, int z)
        {
            var kind = _kind[Index(x, y, z)];
            if (kind is not (Opaque or SeeThrough)) return 0;
            var normal = Chunk.CubeFaces[face].normal;
            int nx = x + (int)normal.X, ny = y + (int)normal.Y, nz = z + (int)normal.Z;
            if (Occludes(KindAt(nx, ny, nz))) return 0;
            var id = _grid[Index(x, y, z)];
            // A see-through block (glass, ice) shows no face against more of itself, as in a chunk
            if (kind == SeeThrough && IdAt(nx, ny, nz) == id) return 0;

            uint ao = 0;
            var corners = ChunkFaceTables.AONeighbors[face];
            for (var c = 0; c < 4; c++)
            {
                var s1 = OccludesAt(x, y, z, corners[c][0]);
                var s2 = OccludesAt(x, y, z, corners[c][1]);
                var cr = OccludesAt(x, y, z, corners[c][2]);
                ao |= (uint)ChunkFaceTables.VertexAO(s1, s2, cr) << (c * 2);
            }

            var sun = SkyOpen(nx, ny, nz) ? 1u : 0u;
            return 0x80000000u | sun << 24 | ao << 16 | id;
        }

        private bool OccludesAt(int x, int y, int z, Vector3 o) =>
            Occludes(KindAt(x + (int)o.X, y + (int)o.Y, z + (int)o.Z));

        // A fluid cell under a cell that is neither fluid nor occluding shows its top sheet
        private uint WaterKey(int x, int y, int z)
        {
            var i = Index(x, y, z);
            if (_kind[i] != Fluid) return 0;
            var above = KindAt(x, y + 1, z);
            if (above == Fluid || Occludes(above)) return 0;
            return 0x80000000u | (uint)_tops[i] << 16 | _grid[i];
        }

        private void EmitFace(int face, int x, int y, int z, ReadOnlySpan<int> size, uint key)
        {
            var block = BlockType.ById[(ushort)key];
            if (block == null) return;
            var min = new Vector3(x * _cell, _cyLo * Chunk.Size + y * _cell, z * _cell);
            var extent = new Vector3(size[0], size[1], size[2]);
            var max = min + extent * _cell;
            Span<byte> shades = stackalloc byte[4];
            for (var c = 0; c < 4; c++)
                shades[c] = ChunkFaceTables.ShadeLut[(face << 2) | (int)(key >> (16 + c * 2) & 3)];
            var sun = (key >> 24 & 1) != 0 ? 1f : LodConfig.CoveredSkyExposure;
            var alpha = (byte)(block.Cutout ? 253 : 255);

            if (block.BiomeTint is { } tint)
            {
                if (tint.Base[face] != BiomeTintFaces.NoTile)
                    AddQuad(_vertices, _indices, face, min, max, extent, tint.Base[face], shades, sun, alpha, null);
                if (tint.Tinted[face] != BiomeTintFaces.NoTile)
                    AddQuad(_vertices, _indices, face, min, max, extent, tint.Tinted[face], shades, sun, alpha,
                        tint.Palette);
                return;
            }

            AddQuad(_vertices, _indices, face, min, max, extent, block.FaceTiles[face], shades, sun, alpha, null);
        }

        private void EmitWater(int x, int y, int z, int w, int h, uint key)
        {
            var block = BlockType.ById[(ushort)key];
            if (block == null) return;
            var surface = _cyLo * Chunk.Size + y * _cell + (key >> 16 & 0xFF) + FluidState.SourceHeight;
            var min = new Vector3(x * _cell, surface - 1f, z * _cell);
            var max = new Vector3((x + w) * _cell, surface, (z + h) * _cell);
            var open = ChunkFaceTables.ShadeLut[(TopFace << 2) | 3];
            Span<byte> shades = [open, open, open, open];
            AddQuad(_waterVertices, _waterIndices, TopFace, min, max, new Vector3(w, 1, h), block.FaceTiles[TopFace],
                shades, 1f, 254, null);
        }

        private void AddQuad(List<Vertex> vertices, List<ushort> indices, int face, Vector3 min, Vector3 max,
            Vector3 extent, ushort tile, ReadOnlySpan<byte> shades, float sun, byte alpha, BiomeTintPalette? palette)
        {
            // Indices are ushort per slice; a region this dense is far beyond any real one, so stop rather than wrap
            if (vertices.Count > ushort.MaxValue - 3)
            {
                if (!_full) Log.WriteLine($"[lod] region L{_level} ({_rx}, {_rz}) passed {ushort.MaxValue} vertices");
                _full = true;
                return;
            }

            ChunkFaceTables.BoxFaceCorners(min, max, face, out var a, out var b, out var c, out var d);
            Span<Vector3> corners = [a, b, c, d];
            var normal = Chunk.CubeFaces[face].normal;
            var start = (ushort)vertices.Count;
            for (var k = 0; k < 4; k++)
            {
                var pos = corners[k];
                _yMin = Math.Min(_yMin, pos.Y);
                _yMax = Math.Max(_yMax, pos.Y);
                var uv = ChunkFaceTables.TiledUv(face, (pos - min) / _cell, extent);
                if (palette is { } p)
                {
                    BiomeTint.Shade(shades[k], SampleTint(p, pos), out var r, out var g, out var bl);
                    vertices.Add(new Vertex(pos, r, g, bl, alpha, uv, tile, sun, 0f, normal, biomeTint: true));
                }
                else
                {
                    vertices.Add(new Vertex(pos, shades[k], shades[k], shades[k], alpha, uv, tile, sun, 0f, normal));
                }
            }

            indices.Add(start);
            indices.Add((ushort)(start + 1));
            indices.Add((ushort)(start + 2));
            indices.Add(start);
            indices.Add((ushort)(start + 2));
            indices.Add((ushort)(start + 3));
        }

        // The tint at a region-local position, bilinear over its chunk column's lattice corners like the chunk mesher
        private Vector3 SampleTint(BiomeTintPalette palette, Vector3 local)
        {
            var grid = palette == BiomeTintPalette.Foliage ? _foliageTint : _grassTint;
            var lattice = _span + 1;
            var cx = Math.Clamp((int)local.X >> Chunk.SizeShift, 0, _span - 1);
            var cz = Math.Clamp((int)local.Z >> Chunk.SizeShift, 0, _span - 1);
            var fx = local.X / Chunk.Size - cx;
            var fz = local.Z / Chunk.Size - cz;
            return BiomeTint.Bilinear(grid[cx * lattice + cz], grid[(cx + 1) * lattice + cz],
                grid[cx * lattice + cz + 1], grid[(cx + 1) * lattice + cz + 1], fx, fz);
        }
    }
}
