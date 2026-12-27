using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Electricity;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The hanging wires' draws: every wire as a run of thin square pieces along its curve (<see cref="WireCurve"/>), wearing
/// the strand of its metal or its rubber, lit where it hangs, and the wire the local player would hang next, tinted red
/// when it cannot be. One instanced draw a strand texture. A wire's pieces are built once (a wire never changes) and its
/// light is sampled again a few wires a frame, so a hundred of them cost next to nothing; far off a wire is drawn a pixel
/// thick rather than dropping out between them. Render thread only.
/// </summary>
internal sealed class WirePasses : IDisposable
{
    // How far from the camera wires are drawn and how far they cast a shadow, in blocks
    private const float DrawDistance = 128f;
    private const float ShadowDistance = 40f;
    // How many pieces' light one frame samples again, and how old a wire's light may grow first
    private const int LightBudget = 512;
    private const float LightMaxAgeSeconds = 0.75f;
    // How wide a pixel is one block off, about: what a wire's thickness is held to
    private const float PixelPerBlock = 0.0012f;
    // How far two pieces reach into each other, so a bend shows no gap
    private const float Overlap = 0.02f;
    private static readonly Vector4 Refused = new(0.95f, 0.15f, 0.1f, 0.75f);

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly Mesh _piece;
    private readonly Dictionary<ushort, uint> _strands = [];
    private readonly Dictionary<int, WirePieces> _wires = [];
    private readonly EntityInstanceBatch _batch = new();
    private readonly List<(Mesh Mesh, uint Skin, Matrix4x4 Model)> _casters = [];
    private int _graphVersion = -1;

    // One wire's pieces, the light where each hangs, the box they fill and when the light was sampled
    private sealed class WirePieces(Matrix4x4[] models, Vector3 min, Vector3 max, uint strand, float thickness)
    {
        public Matrix4x4[] Models { get; } = models;
        public EntityLightSample[] Light { get; } = new EntityLightSample[models.Length];
        public Vector3 Min { get; } = min;
        public Vector3 Max { get; } = max;
        public uint Strand { get; } = strand;
        public float Thickness { get; } = thickness;
        public double LitAt { get; set; } = double.NegativeInfinity;

        // False while the chunks at both ends are unloaded: it would hang from nothing
        public bool Shown { get; set; } = true;

        public float DistanceTo(Vector3 eye) => Vector3.Distance(eye, Vector3.Clamp(eye, Min, Max));
    }

    internal WirePasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _piece = BuildPiece(gl);
        var textures = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var item in ItemRegistry.All.Where(i => i.Wire != null))
        {
            var path = item.Wire!.Strand;
            if (!textures.TryGetValue(path, out var texture))
                textures[path] = texture = TextureLoader.LoadFromFile(gl, path, srgb: true);
            _strands[item.Id] = texture;
        }
    }

    /// <summary>The wires the shadow pass casts this frame (set by the world renderer before its passes).</summary>
    internal WireGraph? Scene { get; set; }

    /// <summary>Draws the wires the camera can see and the one the local player would hang (<paramref name="ghost"/>, null
    /// for none) into the entity pass.</summary>
    internal void Render(Camera camera, WireGraph graph, WirePlan? ghost, double now)
    {
        Sync(graph);
        if (_wires.Count == 0 && ghost == null) return;
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        var budget = LightBudget;
        foreach (var wire in _wires.Values)
        {
            var distance = wire.DistanceTo(camera.Position);
            if (distance > DrawDistance || !frustum.IntersectsAABB(wire.Min, wire.Max)) continue;
            if (now - wire.LitAt > LightMaxAgeSeconds && budget > 0)
            {
                Relight(wire, now);
                budget -= wire.Models.Length;
            }
            if (!wire.Shown) continue;
            Add(wire, distance, viewProj, default);
        }
        if (ghost != null && _strands.TryGetValue(ghost.ItemId, out var strand) && Build(ghost.Curve, strand, ghost.ItemId) is var hanging)
        {
            Relight(hanging, now);
            Add(hanging, hanging.DistanceTo(camera.Position), viewProj, ghost.Possible ? default : Refused);
        }
        _batch.DrawOnSkins(_owner);
    }

    /// <summary>The wire pieces near enough to cast a shadow worth its cost: (mesh, strand, model) each.</summary>
    internal IReadOnlyList<(Mesh Mesh, uint Skin, Matrix4x4 Model)> Casters(WireGraph graph, Frustum frustum, Vector3 eye)
    {
        _casters.Clear();
        Sync(graph);
        foreach (var wire in _wires.Values)
            if (wire.Shown && wire.DistanceTo(eye) <= ShadowDistance && frustum.IntersectsAABB(wire.Min, wire.Max))
                foreach (var model in wire.Models)
                    _casters.Add((_piece, wire.Strand, model));
        return _casters;
    }

    // Builds the pieces of every wire not seen yet and forgets those that are gone
    private void Sync(WireGraph graph)
    {
        if (graph.Version == _graphVersion) return;
        _graphVersion = graph.Version;
        foreach (var id in _wires.Keys.Where(id => graph.Span(id) == null).ToList()) _wires.Remove(id);
        foreach (var (id, span) in graph.Spans)
            if (!_wires.ContainsKey(id) && _strands.TryGetValue(span.ItemId, out var strand))
                _wires[id] = Build(span.Curve, strand, span.ItemId);
    }

    private static WirePieces Build(WireCurve curve, uint strand, ushort itemId)
    {
        var thickness = ItemRegistry.TryGet(itemId)?.Wire is { Insulated: true }
            ? ElectricConfig.InsulatedThickness
            : ElectricConfig.WireThickness;
        var models = new Matrix4x4[curve.Segments];
        for (var i = 0; i < models.Length; i++)
        {
            var from = curve.PointAt(i / (float)models.Length);
            var to = curve.PointAt((i + 1) / (float)models.Length);
            models[i] = Matrix4x4.CreateScale(1f, thickness, thickness)
                        * RailPasses.Oriented(to - from, (from + to) * 0.5f, Vector3.Distance(from, to) + Overlap);
        }
        var (min, max) = curve.Bounds();
        return new WirePieces(models, min - new Vector3(thickness), max + new Vector3(thickness), strand, thickness);
    }

    private void Relight(WirePieces wire, double now)
    {
        for (var i = 0; i < wire.Models.Length; i++) wire.Light[i] = _owner.LightAt(wire.Models[i].Translation);
        wire.LitAt = now;
        wire.Shown = IsLoaded(wire.Models[0]) || IsLoaded(wire.Models[^1]);
    }

    private bool IsLoaded(in Matrix4x4 piece)
    {
        var (x, y, z) = piece.Translation.BlockCell();
        return _owner.LightSource?.ChunkAt(x, y, z) != null;
    }

    private void Add(WirePieces wire, float distance, in Matrix4x4 viewProj, Vector4 tint)
    {
        var grow = MathF.Max(1f, distance * PixelPerBlock / wire.Thickness);
        for (var i = 0; i < wire.Models.Length; i++)
        {
            var model = grow > 1f ? Matrix4x4.CreateScale(1f, grow, grow) * wire.Models[i] : wire.Models[i];
            var light = wire.Light[i];
            _batch.Add(_piece, wire.Strand, glows: false, new EntityInstance
            {
                Model = model, Mvp = model * viewProj, LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f),
                StatusTint = tint,
            });
        }
    }

    // A unit piece along +X about its middle: four long sides, whose texture runs along it, and two ends
    private static Mesh BuildPiece(GL gl)
    {
        var vertices = new List<Vertex>();
        var indices = new List<ushort>();
        foreach (var (normal, corners) in Chunk.CubeFaces)
        {
            var start = (ushort)vertices.Count;
            foreach (var corner in corners)
            {
                var across = normal.Y != 0f ? corner.Z : corner.Y;
                var along = normal.X != 0f ? corner.Z * 0.1f : corner.X;
                vertices.Add(new Vertex(corner - new Vector3(0.5f), 255, 255, 255, 255, new Vector2(along, across), 0, normal: normal));
            }
            indices.AddRange([start, (ushort)(start + 1), (ushort)(start + 2), start, (ushort)(start + 2), (ushort)(start + 3)]);
        }
        return new Mesh(gl, vertices.ToArray(), indices.ToArray());
    }

    /// <summary>Frees the piece and the strands.</summary>
    public void Dispose()
    {
        _piece.Dispose();
        foreach (var texture in _strands.Values.Distinct()) _gl.DeleteTexture(texture);
    }
}
