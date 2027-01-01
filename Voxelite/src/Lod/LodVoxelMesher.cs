using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Lod.Distant;
using VoxelEngine.Map;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Sky.Wonders;

namespace VoxelEngine.Lod;

/// <summary>
/// Meshes one far-LOD region from the real-block cells in the <see cref="LodCellStore"/> (plans/LOD.md): every cell of
/// the region's level is a block <see cref="LodChunkCells.CellBlocks"/> wide wearing its representative block's tiles,
/// one tile per cell, so a far ash wall reads as a giant ash block. Faces between occluding cells are culled; faces on
/// the region's border are always kept, so neighboring regions, levels and hidden pieces never leave a crack, and on
/// level 0 a surface cell keeps its side toward the next chunk column (a skirt, see IsSkirt), so a real chunk standing
/// in for that column never leaves one either. Same-key faces merge within each chunk volume (the texture repeats per
/// cell); a face takes its direction's shade and full sun when open sky is in front of it (no per-corner AO, which at
/// the LOD's range kept most faces from merging for a shading cue too small to see), leaves fill their holes (alpha
/// 253) and fluids are top sheets at their real surface (alpha 254). A face looking into a fluid is submerged with the
/// surface of the fluid column above it baked in, exactly as a chunk face is, so a far sea floor takes the same wet
/// albedo as the real one beside it. The output is ordered by height, direction and chunk volume (<see cref="LodGroup"/>) so
/// a pass can skip any of them. Vertices are region-local in X/Z and absolute in Y. CPU only; safe on any thread.
/// </summary>
internal static class LodVoxelMesher
{
    // The grid's stand-in for "under the scanned band": solid, so the band's bottom faces are never drawn
    private const ushort Below = ushort.MaxValue;
    private const int TopFace = 4;

    // FaceKey's flag for a face looking into a fluid; bits 16-23 then hold its surface (SurfaceAbove), so a merge
    // never joins two faces under different surfaces
    private const uint SubmergedKey = 1u << 25;

    // FaceKey's flag for a skirt face (IsSkirt): it looks into the open cell above its neighbor, not the neighbor
    private const uint SkirtKey = 1u << 26;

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

        var mesh = new Builder(level, rx, rz, buffers);
        if (cyHi < cyLo) return mesh.Finish();
        mesh.Fill(records, cyLo, cyHi, source, baseCx, baseCz);
        mesh.Emit();
        return mesh.Finish();
    }

    /// <summary>The mesh of the outermost ring's region over <paramref name="tile"/>, a cell a chunk.</summary>
    internal static LodMeshData Build(DistantTile tile, IWorldSource source, MeshBufferPool? buffers = null)
    {
        var mesh = new Builder(LodRegion.DistantLevel, tile.X, tile.Z, buffers);
        if (tile.CyHigh < tile.CyLow) return mesh.Finish();
        mesh.Fill(tile, source);
        mesh.Emit();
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
        // A group is _side cells of _cell blocks along each axis and _group blocks; _span groups make the region's side
        private readonly int _level, _rx, _rz, _span, _side, _cell, _group;
        private readonly List<Vertex> _vertices, _waterVertices;
        private readonly List<uint> _indices, _waterIndices;
        private readonly List<LodGroup> _groups = [], _waterGroups = [];
        private int _n, _ny, _cyLo;
        private ushort[] _grid = [];
        private byte[] _kind = [];
        private byte[] _tops = [];
        private int[] _skyTop = [];
        private Vector3[] _grassTint = [], _foliageTint = [], _skyTint = [];
        private float _yMin = float.MaxValue, _yMax = float.MinValue;
        private bool _full, _hasFalls;

        internal Builder(int level, int rx, int rz, MeshBufferPool? buffers)
        {
            _level = level;
            _rx = rx;
            _rz = rz;
            var spec = LodRegion.Levels[level];
            _span = spec.Groups;
            _side = spec.GroupCells;
            _cell = spec.CellSize;
            _group = spec.GroupBlocks;
            _vertices = buffers?.RentVertices() ?? new List<Vertex>(LodRegion.MeshVertexCapacity);
            _indices = buffers?.RentIndices() ?? new List<uint>(LodRegion.MeshIndexCapacity);
            _waterVertices = buffers?.RentTranslucentVertices() ?? new List<Vertex>(LodRegion.WaterVertexCapacity);
            _waterIndices = buffers?.RentTranslucentIndices() ?? new List<uint>(LodRegion.WaterIndexCapacity);
        }

        internal LodMeshData Finish() => new(_level, _rx, _rz, _vertices, _indices, _waterVertices, _waterIndices,
            _yMin == float.MaxValue ? 0f : _yMin, _yMax == float.MinValue ? 0f : _yMax, _groups.ToArray());

        private int Index(int x, int y, int z) => (x * _ny + y) * _n + z;

        // The grid over group rows cyLo..cyHi
        private void Size(int cyLo, int cyHi)
        {
            _cyLo = cyLo;
            _n = _span * _side;
            _ny = (cyHi - cyLo + 1) * _side;
            var count = _n * _ny * _n;
            _grid = t_grid is { } g && g.Length >= count ? g : t_grid = new ushort[count];
            _kind = t_kind is { } k && k.Length >= count ? k : t_kind = new byte[count];
            _tops = t_tops is { } t && t.Length >= count ? t : t_tops = new byte[count];
            _skyTop = t_skyTop is { } s && s.Length >= _n * _n ? s : t_skyTop = new int[_n * _n];
        }

        internal void Fill(DistantTile tile, IWorldSource source)
        {
            Size(MathUtils.FloorDiv(tile.CyLow, _side), MathUtils.FloorDiv(tile.CyHigh, _side));
            var count = _n * _ny * _n;
            Array.Clear(_grid, 0, count);
            Array.Clear(_kind, 0, count);
            Array.Clear(_tops, 0, count);
            for (var x = 0; x < _n; x++)
            for (var z = 0; z < _n; z++)
            {
                var column = x * DistantTile.Columns + z;
                for (var y = Math.Min(_ny, tile.Floor(column) - _cyLo * _side) - 1; y >= 0; y--)
                {
                    _grid[Index(x, y, z)] = Below;
                    _kind[Index(x, y, z)] = Unseen;
                }

                foreach (var cell in tile.CellsOf(column))
                {
                    var i = Index(x, cell.Cy - _cyLo * _side, z);
                    _grid[i] = cell.Id;
                    _kind[i] = KindOfId(cell.Id);
                    _hasFalls |= _kind[i] == Fluid && BlockType.IsFrayingFluid(cell.Id);
                    _tops[i] = cell.FluidTop;
                }
            }

            FillSkyTop();
            FillTintLattice(source, tile.X * DistantTile.Columns, tile.Z * DistantTile.Columns);
        }

        internal void Fill(LodColumnRecord[] records, int cyLo, int cyHi, IWorldSource source, int baseCx, int baseCz)
        {
            Size(cyLo, cyHi);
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
                    _hasFalls |= _kind[i] == Fluid && BlockType.IsFrayingFluid(id);
                    _tops[i] = (byte)(cells?.FluidTop(_level, x, y, z) ?? 0);
                }
            }

            FillSkyTop();
            FillTintLattice(source, baseCx, baseCz);
        }

        // The highest occluding cell of every cell column, for the coarse sky term
        private void FillSkyTop()
        {
            for (var x = 0; x < _n; x++)
            for (var z = 0; z < _n; z++)
            {
                var top = -1;
                for (var y = _ny - 1; y >= 0 && top < 0; y--)
                    if (Occludes(_kind[Index(x, y, z)])) top = y;
                _skyTop[x * _n + z] = top;
            }
        }

        // One tint per group corner (a chunk column's on every level but the outermost), exactly as the chunk mesher's field (and the old far LOD) sampled them
        private void FillTintLattice(IWorldSource source, int baseCx, int baseCz)
        {
            var lattice = _span + 1;
            var step = _group / Chunk.Size;
            _grassTint = new Vector3[lattice * lattice];
            _foliageTint = new Vector3[lattice * lattice];
            _skyTint = new Vector3[lattice * lattice];
            for (var li = 0; li < lattice; li++)
            for (var lj = 0; lj < lattice; lj++)
            {
                var k = li * lattice + lj;
                var (cx, cz) = (baseCx + li * step, baseCz + lj * step);
                if (source.Supplies(cx, cz))
                {
                    var column = source.GetColumn(cx, cz);
                    BiomeTint.TintsFromClimate(column.CornerWarmth, column.CornerWetness, column.CornerSkyFrost,
                        out _grassTint[k], out _foliageTint[k], out _skyTint[k]);
                }
                else
                {
                    BiomeTint.LatticeTints(cx, cz, out _grassTint[k], out _foliageTint[k], out _skyTint[k]);
                }
            }
        }

        private static byte KindOfId(ushort id)
        {
            if (id == Below) return Unseen;
            if (id == 0) return Clear;
            return LodCellRules.KindOf(id) switch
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

        /// <summary>Every face of the grid, in the order <see cref="LodGroup"/> asks for.</summary>
        internal void Emit()
        {
            var volumes = new List<(byte Ci, byte Cj, short Cy)>();
            var slabRows = LodRegion.SlabBlocks / _group;
            var cyEnd = _cyLo + _ny / _side;
            for (var slab = MathUtils.FloorDiv(_cyLo, slabRows) * slabRows; slab < cyEnd; slab += slabRows)
            {
                volumes.Clear();
                for (var m = 0; m < _span * _span; m++)
                {
                    var (ci, cj) = ColumnOfZOrder(m);
                    for (var cy = Math.Max(slab, _cyLo); cy < Math.Min(slab + slabRows, cyEnd); cy++)
                        if (HoldsAny(ci * _side, (cy - _cyLo) * _side, cj * _side))
                            volumes.Add(((byte)ci, (byte)cj, (short)cy));
                }

                for (byte face = 0; face < 6; face++)
                    foreach (var (ci, cj, cy) in volumes)
                    {
                        var before = _vertices.Count;
                        EmitFaces(face, ci * _side, (cy - _cyLo) * _side, cj * _side, water: false);
                        AddGroup(_groups, ci, cj, cy, face, _vertices.Count - before);
                    }

                foreach (var (ci, cj, cy) in volumes)
                {
                    var before = _waterVertices.Count;
                    var (x0, y0, z0) = (ci * _side, (cy - _cyLo) * _side, cj * _side);
                    EmitFaces(TopFace, x0, y0, z0, water: true);
                    if (_hasFalls) EmitFalls(x0, y0, z0);
                    AddGroup(_waterGroups, ci, cj, cy, LodGroup.Water, _waterVertices.Count - before);
                }
            }

            _groups.AddRange(_waterGroups);
        }

        private static void AddGroup(List<LodGroup> groups, byte ci, byte cj, short cy, byte face, int vertices)
        {
            if (vertices > 0) groups.Add(new LodGroup(ci, cj, cy, face, (ushort)(vertices / 4)));
        }

        private bool HoldsAny(int x0, int y0, int z0)
        {
            for (var x = x0; x < x0 + _side; x++)
            for (var y = y0; y < y0 + _side; y++)
                if (_kind.AsSpan(Index(x, y, z0), _side).ContainsAnyExcept(Clear, Unseen))
                    return true;
            return false;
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
                    var w = 1;
                    while (u + w < side && mask[(u + w) * side + v] == key) w++;
                    var h = 1;
                    while (v + h < side && RowMatches(mask, side, u, w, v + h, key)) h++;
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

        // 0 when the cell shows no face this way; else the block id and the sun bit
        private uint FaceKey(int face, int x, int y, int z)
        {
            var kind = _kind[Index(x, y, z)];
            if (kind is not (Opaque or SeeThrough)) return 0;
            var normal = Chunk.CubeFaces[face].normal;
            int nx = x + (int)normal.X, ny = y + (int)normal.Y, nz = z + (int)normal.Z;
            var id = _grid[Index(x, y, z)];
            var key = 0x80000000u;
            if (Occludes(KindAt(nx, ny, nz)))
            {
                if (!IsSkirt(face, x, z, nx, ny, nz)) return 0;
                key |= SkirtKey;
                ny++;
            }
            // A see-through block (glass, ice) shows no face against more of itself, as in a chunk
            else if (kind == SeeThrough && IdAt(nx, ny, nz) == id) return 0;
            else if (face != TopFace) id = UnderSnow(x, y, z, id);

            key |= id;
            if (SkyOpen(nx, ny, nz)) key |= 1u << 24;
            if (KindAt(nx, ny, nz) == Fluid) key |= SubmergedKey | (uint)(SurfaceAbove(nx, ny, nz) & 0xFF) << 16;
            return key;
        }

        // What the side of a cell shows: snow lies on top only, so a snowed cell's sides are the block it lies on, or a snowed
        // forest would be white from the side too. The ground's own cell went to the snow (LodSnow); the one under it is the closest
        private ushort UnderSnow(int x, int y, int z, ushort id)
        {
            if (MapColors.KindOf(id) != MapCellKind.Cover || KindAt(x, y - 1, z) != Opaque) return id;
            return IdAt(x, y - 1, z);
        }

        // A skirt is the side face of a cell toward the next chunk column where the cell beside it there is that
        // column's surface (solid with open space above). Buried while both columns' groups draw; once the real chunk
        // stands in for the neighbor, it closes the slit a cell rounded up above the real ground would leave (a 2-block
        // cell is solid at two of its eight blocks), where the eye would look through to nothing (LodCoverPass). Level 0
        // there: the chunks end inside its ring, so no coarser group ever borders one. The outermost ring does the same
        // between its regions' quarters, each of which a finer region may stand in for
        private bool IsSkirt(int face, int x, int z, int nx, int ny, int nz)
        {
            if (face >= TopFace || _level is not (0 or LodRegion.DistantLevel)) return false;
            var piece = _level == 0 ? _side : _n / 2;
            return (x / piece != nx / piece || z / piece != nz / piece)
                           && KindAt(nx, ny, nz) == Opaque && !Occludes(KindAt(nx, ny + 1, nz));
        }

        // The surface of the fluid column the fluid cell (x, y, z) belongs to, in blocks above the grid's bottom:
        // its highest fluid cell's top block, where EmitWater draws that column's sheet
        private int SurfaceAbove(int x, int y, int z)
        {
            while (KindAt(x, y + 1, z) == Fluid) y++;
            return y * _cell + _tops[Index(x, y, z)];
        }

        // World Y of a fluid surface whose top block lies this many blocks above the grid's bottom
        private float SurfaceWorldY(int blocksAboveBottom) =>
            _cyLo * _group + blocksAboveBottom + FluidState.SourceHeight;

        // A fluid cell under a cell that is neither fluid nor occluding shows its top sheet
        private uint WaterKey(int x, int y, int z)
        {
            var i = Index(x, y, z);
            if (_kind[i] != Fluid) return 0;
            var above = KindAt(x, y + 1, z);
            if (above == Fluid || Occludes(above) || IsStrandTop(x, y, z)) return 0;
            return 0x80000000u | (uint)_tops[i] << 16 | _grid[i];
        }

        // The top of a strand of spray that starts beside a taller part of its fall: no sheet closes it
        private bool IsStrandTop(int x, int y, int z)
        {
            var id = IdAt(x, y, z);
            if (!BlockType.IsFrayingFluid(id) || IdAt(x, y - 1, z) != id) return false;
            return IdAt(x - 1, y + 1, z) == id || IdAt(x + 1, y + 1, z) == id || IdAt(x, y + 1, z - 1) == id || IdAt(x, y + 1, z + 1) == id;
        }

        // The sides of the falls that fray into spray, the only fluid sides drawn from afar. The cells hold no state, so how
        // thin the water is comes from how far down its fall a cell lies
        private void EmitFalls(int x0, int y0, int z0)
        {
            for (var x = x0; x < x0 + _side; x++)
            for (var y = y0; y < y0 + _side; y++)
            for (var z = z0; z < z0 + _side; z++)
            {
                var id = _grid[Index(x, y, z)];
                if (_kind[Index(x, y, z)] != Fluid || !BlockType.IsFrayingFluid(id)) continue;
                int top = y, bottom = y;
                while (IdAt(x, top + 1, z) == id) top++;
                while (IdAt(x, bottom - 1, z) == id) bottom--;
                var rows = top - bottom + 1;
                // A step of the stream, not its fall
                if (rows * _cell < LodConfig.LeastFallBlocks) continue;
                EmitFallSides(x, y, z, BlockType.ById[id]!.Top, (top - y) / (float)rows, (top - y + 1) / (float)rows);
            }
        }

        private void EmitFallSides(int x, int y, int z, ushort tile, float downTop, float downBottom)
        {
            var min = new Vector3(x * _cell, _cyLo * _group + y * _cell, z * _cell);
            var max = min + new Vector3(_cell);
            ushort whole = Vertex.EncodeWaterVeil(SkyFall.ThinnessAt(downTop)), thin = Vertex.EncodeWaterVeil(SkyFall.ThinnessAt(downBottom));
            Span<byte> shades = stackalloc byte[4];
            for (var face = 0; face < TopFace; face++)
            {
                var normal = Chunk.CubeFaces[face].normal;
                var beside = KindAt(x + (int)normal.X, y, z + (int)normal.Z);
                if (beside == Fluid || Occludes(beside)) continue;
                shades.Fill(ChunkFaceTables.ShadeLut[(face << 2) | 3]);
                var first = _waterVertices.Count;
                AddQuad(_waterVertices, _waterIndices, face, face, min, max, Vector3.One, tile, shades, 1f, 254, null, 0);
                foreach (ref var vertex in CollectionsMarshal.AsSpan(_waterVertices)[first..])
                    vertex.WaterSurface = vertex.Position.Y > min.Y + 0.5f * _cell ? whole : thin;
            }
        }

        private void EmitFace(int face, int x, int y, int z, ReadOnlySpan<int> size, uint key)
        {
            var block = BlockType.ById[(ushort)key];
            if (block == null) return;
            var min = new Vector3(x * _cell, _cyLo * _group + y * _cell, z * _cell);
            var extent = new Vector3(size[0], size[1], size[2]);
            var max = min + extent * _cell;
            var skirt = (key & SkirtKey) != 0;
            // A skirt stands in for ground the real chunk beside it has lower, so it wears that ground's look: the top
            // tile, shade and normal, never a dark side strip
            var look = skirt ? TopFace : face;
            var shade = ChunkFaceTables.ShadeLut[(look << 2) | 3];
            Span<byte> shades = [shade, shade, shade, shade];
            var sun = (key >> 24 & 1) != 0 ? 1f : LodConfig.CoveredSkyExposure;
            var alpha = block.Cutout && block.FarTop == null ? Vertex.OpaqueFoliageAlpha : (byte)255;
            var normal = Chunk.CubeFaces[face].normal;
            // The open cell the face looks into: the one beside it, or above that for a skirt
            var frontY = y + (int)normal.Y + (skirt ? 1 : 0);
            var wet = (key & SubmergedKey) != 0
                ? Vertex.EncodeWaterSurface(SurfaceWorldY(SurfaceAbove(x + (int)normal.X, frontY, z + (int)normal.Z)))
                : (ushort)0;

            if (block.BiomeTint is { } tint)
            {
                if (tint.Base[look] != BiomeTintFaces.NoTile)
                    AddQuad(_vertices, _indices, face, look, min, max, extent, tint.Base[look], shades, sun, alpha, null,
                        wet);
                if (tint.Tinted[look] != BiomeTintFaces.NoTile)
                    AddQuad(_vertices, _indices, face, look, min, max, extent, tint.Tinted[look], shades, sun, alpha,
                        tint.Palette, wet);
                return;
            }

            AddQuad(_vertices, _indices, face, look, min, max, extent, block.FarTop ?? block.FaceTiles[look], shades, sun, alpha,
                null, wet);
        }

        private void EmitWater(int x, int y, int z, int w, int h, uint key)
        {
            var block = BlockType.ById[(ushort)key];
            if (block == null) return;
            var surface = SurfaceWorldY(y * _cell + (int)(key >> 16 & 0xFF));
            var min = new Vector3(x * _cell, surface - 1f, z * _cell);
            var max = new Vector3((x + w) * _cell, surface, (z + h) * _cell);
            var open = ChunkFaceTables.ShadeLut[(TopFace << 2) | 3];
            Span<byte> shades = [open, open, open, open];
            AddQuad(_waterVertices, _waterIndices, TopFace, TopFace, min, max, new Vector3(w, 1, h),
                block.FaceTiles[TopFace], shades, 1f, 254, null, 0);
        }

        // face: the quad's geometry; normalFace: the face whose normal it is lit by (a skirt's is the top's);
        // waterSurface: the baked Vertex.WaterSurface of a submerged face, 0 on any other
        private void AddQuad(List<Vertex> vertices, List<uint> indices, int face, int normalFace, Vector3 min,
            Vector3 max, Vector3 extent, ushort tile, ReadOnlySpan<byte> shades, float sun, byte alpha,
            BiomeTintPalette? palette, ushort waterSurface)
        {
            var submerged = waterSurface != 0;
            var most = ReferenceEquals(vertices, _waterVertices) ? LodRegion.MaxWaterVertices : LodRegion.MaxVertices;
            if (vertices.Count >= most)
            {
                if (!_full) Log.WriteLine($"[lod] region L{_level} ({_rx}, {_rz}) passed {most} vertices");
                _full = true;
                return;
            }

            ChunkFaceTables.BoxFaceCorners(min, max, face, out var a, out var b, out var c, out var d);
            Span<Vector3> corners = [a, b, c, d];
            var normal = Chunk.CubeFaces[normalFace].normal;
            var start = (uint)vertices.Count;
            for (var k = 0; k < 4; k++)
            {
                var pos = corners[k];
                _yMin = Math.Min(_yMin, pos.Y);
                _yMax = Math.Max(_yMax, pos.Y);
                var uv = ChunkFaceTables.TiledUv(face, (pos - min) / _cell, extent);
                if (LodLevelTint.IsOn)
                {
                    var (r, g, bl) = LodLevelTint.Of(_level, shades[k]);
                    vertices.Add(new Vertex(pos, r, g, bl, alpha, uv, tile, sun, 0f, normal, submerged: submerged,
                        waterSurface: waterSurface));
                }
                else if (palette is { } p)
                {
                    BiomeTint.Shade(shades[k], SampleTint(p, pos), out var red, out var green, out var blue);
                    vertices.Add(new Vertex(pos, red, green, blue, alpha, uv, tile, sun, 0f, normal, submerged: submerged,
                        waterSurface: waterSurface, biomeTint: true));
                }
                else
                {
                    vertices.Add(new Vertex(pos, shades[k], shades[k], shades[k], alpha, uv, tile, sun, 0f, normal,
                        submerged: submerged, waterSurface: waterSurface));
                }
            }

            indices.Add(start);
            indices.Add(start + 1);
            indices.Add(start + 2);
            indices.Add(start);
            indices.Add(start + 2);
            indices.Add(start + 3);
        }

        // The tint at a region-local position, bilinear over its group's lattice corners like the chunk mesher
        private Vector3 SampleTint(BiomeTintPalette palette, Vector3 local)
        {
            var grid = palette switch
            {
                BiomeTintPalette.Foliage => _foliageTint,
                BiomeTintPalette.Sky => _skyTint,
                _ => _grassTint,
            };
            var lattice = _span + 1;
            var cx = Math.Clamp((int)local.X / _group, 0, _span - 1);
            var cz = Math.Clamp((int)local.Z / _group, 0, _span - 1);
            var fx = local.X / _group - cx;
            var fz = local.Z / _group - cz;
            return BiomeTint.Bilinear(grid[cx * lattice + cz], grid[(cx + 1) * lattice + cz],
                grid[cx * lattice + cz + 1], grid[(cx + 1) * lattice + cz + 1], fx, fz);
        }
    }
}
