using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Effects.Fire;
using VoxelEngine.Graphics;
using VoxelEngine.Simulation.Fire;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// Draws the blocks on fire (<see cref="BlockFireManager"/>) as one batch, however many burn: each burning cell's
/// own mesh (<see cref="CellMesher"/>) turned into char quads and flame sheets (<see cref="BlockFireGeometry"/>),
/// all cells in one vertex buffer and two draws, the char blended over the block and the flames as opaque cutout
/// pixels that write depth, so nothing is sorted. A cell is meshed when it catches and again every
/// <see cref="RefreshSeconds"/> (a few cells a frame), so a face a burnt neighbor bared gets its flames; the buffer
/// is rebuilt only when a cell's geometry or the burning set changed. Nothing burning costs one count check.
/// Render thread only.
/// </summary>
public sealed class BlockFireRenderer : IDisposable
{
    // How old a cell's mesh may grow before it is read again, and how many cells a frame are
    private const double RefreshSeconds = 1.5;
    private const int RefreshPerFrame = 12;
    private const int NewPerFrame = 96;

    // The box flames stand round where the chunk draws nothing for a burning cell: a chest's body
    private static readonly Vector3 ObjectBoxMin = new(1f / 16f, 0f, 1f / 16f);
    private static readonly Vector3 ObjectBoxMax = new(15f / 16f, 14f / 16f, 15f / 16f);

    private sealed class Entry
    {
        public FireVertex[] Vertices = [];
        public double MeshedAt;
        public bool Seen;
    }

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private int _vboCapacity;
    private int _quadCapacity;
    private bool _disposed;

    private readonly CellMesher _mesher = new();
    private readonly List<Vertex> _cellVertices = [];
    private readonly List<uint> _cellIndices = [];
    private readonly List<FireVertex> _scratch = [];
    private readonly Dictionary<long, Entry> _entries = new();
    private readonly List<long> _gone = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private FireVertex[] _batch = new FireVertex[1024];
    private int _charVertices;
    private int _flameVertices;
    private int _seenVersion = -1;
    private Vector3 _seenEye;
    private bool _dirty;

    /// <summary>How many burning cells the last frame drew.</summary>
    public int DrawnCells => _entries.Count;

    public BlockFireRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/block-fire-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/block-fire-fragment.glsl"));
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        _ebo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        unsafe
        {
            // FireVertex: position 0, uv + layer 12, mode/seed/start/duration 24, width/height/taper 40
            gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, FireVertex.Size, (void*)0);
            gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, FireVertex.Size, (void*)12);
            gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, FireVertex.Size, (void*)24);
            gl.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false, FireVertex.Size, (void*)40);
        }
        for (uint i = 0; i < 4; i++) gl.EnableVertexAttribArray(i);
        gl.BindVertexArray(0);
    }

    /// <summary>
    /// Draws every burning cell within <see cref="FireConfig.DrawDistance"/> of <paramref name="cameraPos"/> (at most
    /// <see cref="FireConfig.MaxDrawnCells"/>). Binds <paramref name="atlas"/> (the block tile array) on unit 0 and
    /// leaves blending, depth writes and face culling as the particle passes expect them.
    /// </summary>
    public void Render(BlockFireManager fires, ChunkManager chunks, Matrix4x4 viewProj, Vector3 cameraPos, uint atlas,
        Vector3 fogColor, float fogNear, float fogFar)
    {
        if (fires.Count == 0)
        {
            if (_entries.Count > 0)
            {
                _entries.Clear();
                _charVertices = _flameVertices = 0;
            }
            _seenVersion = fires.Version;
            return;
        }

        var now = _clock.Elapsed.TotalSeconds;
        Sync(fires, chunks, cameraPos, now);
        Refresh(fires, chunks, now);
        if (_dirty) Rebuild();
        var total = _charVertices + _flameVertices;
        if (total == 0) return;

        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", cameraPos);
        _shader.SetUniform("uNow", (float)now);
        _shader.SetUniform("uFogColor", fogColor);
        _shader.SetUniform("uFogNear", fogNear);
        _shader.SetUniform("uFogFar", fogFar);
        _shader.SetUniform("uAtlas", 0);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, atlas);

        _gl.BindVertexArray(_vao);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        unsafe
        {
            if (_charVertices > 0)
            {
                // On the block's own faces: pulled toward the eye a hair, never written to depth
                _gl.DepthMask(false);
                _gl.Enable(EnableCap.PolygonOffsetFill);
                _gl.PolygonOffset(-1f, -1f);
                _gl.DrawElements(PrimitiveType.Triangles, (uint)(_charVertices / 4 * 6), DrawElementsType.UnsignedInt, null);
                _gl.Disable(EnableCap.PolygonOffsetFill);
            }
            if (_flameVertices > 0)
            {
                // Sheets show from both sides; their pixels are opaque, so they write depth and need no order
                _gl.DepthMask(true);
                var culled = _gl.IsEnabled(EnableCap.CullFace);
                _gl.Disable(EnableCap.CullFace);
                _gl.DrawElements(PrimitiveType.Triangles, (uint)(_flameVertices / 4 * 6), DrawElementsType.UnsignedInt,
                    (void*)(_charVertices / 4 * 6 * sizeof(uint)));
                if (culled) _gl.Enable(EnableCap.CullFace);
            }
        }
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
    }

    // Brings the entries in step with the burning set: drops the cells that stopped burning or left the draw
    // distance and meshes the new ones (a frame's share of them)
    private void Sync(BlockFireManager fires, ChunkManager chunks, Vector3 eye, double now)
    {
        if (_seenVersion == fires.Version && Vector3.DistanceSquared(eye, _seenEye) < 16f) return;
        var complete = true;
        var added = 0;
        const float reach = FireConfig.DrawDistance * FireConfig.DrawDistance;
        foreach (var entry in _entries.Values) entry.Seen = false;
        foreach (var (key, cell) in fires.Cells)
        {
            CellKey.Unpack(key, out var x, out var y, out var z);
            if (Vector3.DistanceSquared(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), eye) > reach) continue;
            if (_entries.TryGetValue(key, out var known))
            {
                known.Seen = true;
                continue;
            }
            if (_entries.Count >= FireConfig.MaxDrawnCells) continue;
            if (added >= NewPerFrame)
            {
                complete = false;
                continue;
            }
            added++;
            var fresh = new Entry { Seen = true };
            Mesh(fresh, cell, chunks, x, y, z, now);
            _entries[key] = fresh;
            _dirty = true;
        }
        _gone.Clear();
        foreach (var (key, entry) in _entries)
            if (!entry.Seen) _gone.Add(key);
        foreach (var key in _gone) _entries.Remove(key);
        _dirty |= _gone.Count > 0;
        if (!complete) return;
        _seenVersion = fires.Version;
        _seenEye = eye;
    }

    // Reads the oldest few cells' meshes again: a neighbor that burnt away bares a face, a clock the server corrected
    private void Refresh(BlockFireManager fires, ChunkManager chunks, double now)
    {
        var budget = RefreshPerFrame;
        foreach (var (key, entry) in _entries)
        {
            if (now - entry.MeshedAt < RefreshSeconds) continue;
            if (!fires.Cells.TryGetValue(key, out var cell)) continue;
            CellKey.Unpack(key, out var x, out var y, out var z);
            var before = entry.Vertices;
            Mesh(entry, cell, chunks, x, y, z, now);
            _dirty |= !before.AsSpan().SequenceEqual(entry.Vertices);
            if (--budget == 0) return;
        }
    }

    private void Mesh(Entry entry, BurningCell cell, ChunkManager chunks, int x, int y, int z, double now)
    {
        entry.MeshedAt = now;
        _scratch.Clear();
        var origin = new Vector3(x, y, z);
        // The clock when it caught, to a tenth: a refresh of an unchanged cell then yields the same vertices
        var start = MathF.Round((float)(now - cell.Elapsed) * 10f) / 10f;
        if (cell.IsSpark)
            BlockFireGeometry.AppendSpark(_scratch, origin, cell.Face, start, cell.Duration);
        else if (_mesher.TryMesh(chunks, x, y, z, _cellVertices, _cellIndices) && _cellVertices.Count > 0)
            BlockFireGeometry.Append(_scratch, _cellVertices, origin, start, cell.Duration);
        else if (chunks.TryGetCell(x, y, z, out var id, out _) && id != 0 && !BlockType.IsGreedy(id))
            // Drawn as an object, not by its chunk (a chest): flames round its box
            BlockFireGeometry.AppendBox(_scratch, origin, ObjectBoxMin, ObjectBoxMax, start, cell.Duration);
        if (entry.Vertices.Length > 0 && _scratch.Count == entry.Vertices.Length
            && MathF.Abs(entry.Vertices[0].Start - start) < 0.35f)
        {
            // Keep the clock it has: the tick's half-second steps must not jitter the char
            for (var i = 0; i < _scratch.Count; i++)
                _scratch[i] = _scratch[i] with { Start = entry.Vertices[0].Start };
        }
        entry.Vertices = _scratch.ToArray();
    }

    // One buffer: every cell's char quads first, then every flame sheet, so each is one draw
    private void Rebuild()
    {
        _dirty = false;
        var total = 0;
        foreach (var entry in _entries.Values) total += entry.Vertices.Length;
        if (_batch.Length < total) _batch = new FireVertex[Math.Max(total, _batch.Length * 2)];
        var at = 0;
        foreach (var entry in _entries.Values)
            foreach (var vertex in entry.Vertices)
                if (vertex.Mode == FireVertex.CharMode) _batch[at++] = vertex;
        _charVertices = at;
        foreach (var entry in _entries.Values)
            foreach (var vertex in entry.Vertices)
                if (vertex.Mode != FireVertex.CharMode) _batch[at++] = vertex;
        _flameVertices = at - _charVertices;

        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        if (_vboCapacity < total)
        {
            _vboCapacity = _batch.Length;
            _gl.BufferData<FireVertex>(BufferTargetARB.ArrayBuffer, (nuint)(_vboCapacity * FireVertex.Size),
                new ReadOnlySpan<FireVertex>(_batch), BufferUsageARB.DynamicDraw);
        }
        else
        {
            _gl.BufferSubData<FireVertex>(BufferTargetARB.ArrayBuffer, 0, new ReadOnlySpan<FireVertex>(_batch, 0, total));
        }
        GrowIndices(total / 4);
        _gl.BindVertexArray(0);
    }

    // Quad indices 0-1-2, 0-2-3 for every quad the buffer may hold
    private void GrowIndices(int quads)
    {
        if (quads <= _quadCapacity) return;
        _quadCapacity = Math.Max(quads, _quadCapacity * 2);
        var indices = new uint[_quadCapacity * 6];
        for (var q = 0; q < _quadCapacity; q++)
        {
            var v = (uint)(q * 4);
            indices[q * 6] = v;
            indices[q * 6 + 1] = v + 1;
            indices[q * 6 + 2] = v + 2;
            indices[q * 6 + 3] = v;
            indices[q * 6 + 4] = v + 2;
            indices[q * 6 + 5] = v + 3;
        }
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        _gl.BufferData<uint>(BufferTargetARB.ElementArrayBuffer, (nuint)(indices.Length * sizeof(uint)), indices,
            BufferUsageARB.StaticDraw);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
