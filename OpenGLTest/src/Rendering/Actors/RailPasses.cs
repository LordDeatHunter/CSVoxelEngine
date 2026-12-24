using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The railway's draws: every span as track pieces (<see cref="RailModels"/>) set end to end along its curve, each lit by
/// the world where it lies; the carts, posed between their steps and leaning into curves; the ghost of the span the
/// local player would lay next, tinted green or red, or the first pieces of the start it would set; the section it points
/// out, tinted, with its cracks (<see cref="RenderCracks"/>); and at each switch the first piece of every way it is set to,
/// tinted gold. One instanced draw a mesh and skin. A span's piece matrices are built once (a span never changes) and
/// its light is sampled again a few spans a frame, so hundreds of spans cost little. Render thread only.
/// </summary>
internal sealed class RailPasses : IDisposable
{
    // How far from the camera track is drawn, in blocks
    private const float DrawDistance = 192f;
    // How many piece light samples one frame refreshes, and how old a span's light may grow first
    private const int LightBudget = 768;
    private const float LightMaxAgeSeconds = 0.5f;
    // The tints: the ghost a plan allows, the ghost it refuses, a switch's set way (linear rgb, mix weight)
    private static readonly Vector4 GhostOk = new(0.2f, 0.85f, 0.25f, 0.6f);
    private static readonly Vector4 GhostRefused = new(0.95f, 0.15f, 0.1f, 0.6f);
    private static readonly Vector4 SwitchWay = new(1f, 0.75f, 0.15f, 0.55f);
    // ...a start on free ground (one that joins track there is green, like an allowed plan), and the section pointed out
    private static readonly Vector4 StartFree = new(0.25f, 0.65f, 1f, 0.6f);
    private static readonly Vector4 MarkedTint = new(0.75f, 0.9f, 1f, 0.4f);
    // How many pieces the start's preview is long, and how far a blow lifts the section it lands on, in blocks
    private const int StartPieces = 3;
    private const float PopLift = 0.07f;

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly Mesh? _piece;
    private readonly Dictionary<string, Mesh> _cartMeshes = [];
    private readonly uint _newSkin;
    private readonly uint _oldSkin;
    private readonly uint _cartSkin;
    private readonly Dictionary<int, SpanPieces> _spans = [];
    private readonly List<int> _gone = [];
    private readonly EntityInstanceBatch _batch = new();
    private readonly List<(Mesh Mesh, uint Skin, Matrix4x4 Model)> _casters = [];
    private int _graphVersion = -1;
    private double _clock;

    // One span's pieces: their matrices, light points and light, the world box they fill, and when the light was sampled
    private sealed class SpanPieces(Matrix4x4[] models, Vector3[] lightAt, Vector3 min, Vector3 max, uint skin, float step)
    {
        /// <summary>How far along the span the middle of a piece lies.</summary>
        public float AlongOf(int piece) => (piece + 0.5f) * step;

        public Matrix4x4[] Models { get; } = models;
        public Vector3[] LightAt { get; } = lightAt;
        public EntityLightSample[] Light { get; } = new EntityLightSample[models.Length];
        public Vector3 Min { get; } = min;
        public Vector3 Max { get; } = max;
        public uint Skin { get; } = skin;
        public double LitAt { get; set; } = double.NegativeInfinity;
    }

    internal RailPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        if (!RailModels.IsLoaded) return;
        _piece = PlayerRig.BuildMeshes(gl, RailModels.Track)[RailModels.PiecePart];
        _cartMeshes = PlayerRig.BuildMeshes(gl, RailModels.Cart);
        var root = ContentRegistry.AssetsRoot;
        _newSkin = TextureLoader.LoadFromFile(gl, RailModels.SkinPath(root, RailModels.TrackSkin(TrackLook.New)), srgb: true);
        _oldSkin = TextureLoader.LoadFromFile(gl, RailModels.SkinPath(root, RailModels.TrackSkin(TrackLook.Old)), srgb: true);
        _cartSkin = TextureLoader.LoadFromFile(gl, RailModels.SkinPath(root, RailModels.CartSkin), srgb: true);
    }

    /// <summary>The railway the shadow pass casts this frame (set by the world renderer before its passes).</summary>
    internal RailwaySystem? Scene { get; set; }

    /// <summary>
    /// Draws the track, the carts, the local player's ghost or next start, the section it points out
    /// (<paramref name="mark"/>, null for none) and the switch ways the camera can see into the entity pass.
    /// </summary>
    internal void Render(Camera camera, RailwaySystem rail, TrackMark? mark, double now)
    {
        if (camera == null || _piece == null) return;
        _clock = now;
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        Sync(rail.Graph);
        var eye = camera.Position;
        var budget = LightBudget;
        foreach (var (id, pieces) in _spans)
        {
            if (!Visible(pieces, frustum, eye)) continue;
            if (_clock - pieces.LitAt > LightMaxAgeSeconds && budget > 0)
            {
                Relight(pieces);
                budget -= pieces.Models.Length;
            }
            var marked = mark is { } m && m.SpanId == id ? mark : null;
            for (var i = 0; i < pieces.Models.Length; i++)
                if (marked is { } on && on.Section.Holds(pieces.AlongOf(i)))
                    Add(_piece, pieces.Skin, Lifted(pieces.Models[i], on), viewProj, pieces.Light[i], MarkedTint);
                else
                    Add(_piece, pieces.Skin, pieces.Models[i], viewProj, pieces.Light[i], default);
        }
        AddSwitchWays(rail.Graph, frustum, viewProj, eye);
        if (rail.Ghost is { } ghost) AddGhost(ghost, viewProj);
        else if (rail.NextStart is { } start) AddStart(start, viewProj);
        foreach (var cart in rail.Carts.Carts)
            AddCart(cart, rail.Carts.Blend, frustum, viewProj);
        Draw();
    }

    /// <summary>
    /// Draws the cracks of the section being mined over its pieces: the blocks' break sprite, seen from above
    /// (<c>uPlanar</c> in break-vertex.glsl), so it breaks across rails and sleepers alike.
    /// </summary>
    internal void RenderCracks(Camera camera, TrackMark mark)
    {
        if (_piece == null || mark.Progress <= 0f || !_spans.TryGetValue(mark.SpanId, out var pieces)) return;
        var shader = _owner.BreakShader;
        shader.Use();
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        shader.SetUniform("uFrame", (float)Math.Clamp((int)(mark.Progress * PlayerConfig.BreakOverlayFrames), 0,
            PlayerConfig.BreakOverlayFrames - 1));
        shader.SetUniform("uPlanar", 1f);
        _owner.Units.BindUnit(0, TextureTarget.Texture2DArray, _owner.BreakProgressTexture);
        var viewProj = camera.GetViewProjection();
        for (var i = 0; i < pieces.Models.Length; i++)
        {
            if (!mark.Section.Holds(pieces.AlongOf(i))) continue;
            // Two pieces share one square of the sprite, so it runs on over the joint between them
            shader.SetUniform("uUvOffset", new Vector2(i % 2 == 0 ? 0.25f : 0.75f, 0.5f));
            shader.SetUniform("uUvScale", Vector2.One);
            // A hair larger than the piece, so the cracks never fight its faces
            shader.SetUniform("uMVP", Matrix4x4.CreateScale(1.01f, 1.04f, 1.01f) * Lifted(pieces.Models[i], mark) * viewProj);
            _piece.Render();
        }
        shader.SetUniform("uPlanar", 0f);
        _gl.DepthMask(true);
    }

    // A piece of the section just hit, hopping off its bed
    private static Matrix4x4 Lifted(in Matrix4x4 model, TrackMark mark) =>
        mark.Pop <= 0f ? model : model * Matrix4x4.CreateTranslation(0f, PopLift * mark.Pop, 0f);

    /// <summary>The track pieces and carts inside the near light box, as shadow casters: (mesh, skin, model) each.</summary>
    internal IReadOnlyList<(Mesh Mesh, uint Skin, Matrix4x4 Model)> Casters(RailwaySystem rail, Frustum frustum, Vector3 eye)
    {
        _casters.Clear();
        if (_piece == null) return _casters;
        Sync(rail.Graph);
        foreach (var (_, pieces) in _spans)
        {
            if (!Visible(pieces, frustum, eye)) continue;
            foreach (var model in pieces.Models) _casters.Add((_piece, pieces.Skin, model));
        }
        foreach (var cart in rail.Carts.Carts)
        {
            var model = CartMatrix(cart.PoseAt(rail.Carts.Blend));
            foreach (var part in PartsOf(cart))
                _casters.Add((_cartMeshes[part], _cartSkin, model));
        }
        return _casters;
    }

    // --- Spans ---

    // Builds the pieces of every span not seen yet and forgets the spans that are gone; a span never changes once laid
    private void Sync(TrackGraph graph)
    {
        if (graph.Version == _graphVersion) return;
        _graphVersion = graph.Version;
        _gone.Clear();
        foreach (var id in _spans.Keys)
            if (graph.Span(id) == null)
                _gone.Add(id);
        foreach (var id in _gone) _spans.Remove(id);
        foreach (var (id, span) in graph.Spans)
            if (!_spans.ContainsKey(id))
                _spans[id] = Build(span.Curve, span.Look == TrackLook.Old ? _oldSkin : _newSkin);
    }

    private static SpanPieces Build(TrackCurve curve, uint skin)
    {
        var count = Math.Max(1, (int)MathF.Round(curve.Length / RailModels.PieceLength));
        var step = curve.Length / count;
        var models = new Matrix4x4[count];
        var lightAt = new Vector3[count];
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (var i = 0; i < count; i++)
        {
            var along = (i + 0.5f) * step;
            var point = curve.PointAt(along);
            // A touch longer than the gap between pieces, so a curve shows no seam
            models[i] = Oriented(curve.DirectionAt(along), point, step / RailModels.PieceLength * 1.04f);
            lightAt[i] = point + new Vector3(0f, 0.3f, 0f);
            min = Vector3.Min(min, point - new Vector3(0.6f));
            max = Vector3.Max(max, point + new Vector3(0.6f));
        }
        return new SpanPieces(models, lightAt, min, max, skin, step);
    }

    private static bool Visible(SpanPieces pieces, Frustum frustum, Vector3 eye)
    {
        var nearest = Vector3.Clamp(eye, pieces.Min, pieces.Max);
        return Vector3.DistanceSquared(nearest, eye) <= DrawDistance * DrawDistance && frustum.IntersectsAABB(pieces.Min, pieces.Max);
    }

    private void Relight(SpanPieces pieces)
    {
        for (var i = 0; i < pieces.LightAt.Length; i++)
            pieces.Light[i] = _owner.LightAt(pieces.LightAt[i]);
        pieces.LitAt = _clock;
    }

    // --- Switches and the ghost ---

    // At each switch, the first piece of the way each side is set to, tinted
    private void AddSwitchWays(TrackGraph graph, Frustum frustum, in Matrix4x4 viewProj, Vector3 eye)
    {
        foreach (var node in graph.Nodes.Values)
        {
            if (!node.IsSwitch || Vector3.DistanceSquared(node.Position, eye) > DrawDistance * DrawDistance) continue;
            if (!frustum.IntersectsAABB(node.Position - new Vector3(1f), node.Position + new Vector3(1f))) continue;
            var light = _owner.LightAt(node.Position + new Vector3(0f, 0.3f, 0f));
            foreach (var sign in (ReadOnlySpan<int>)[1, -1])
            {
                if (node.Side(sign).Count < 2 || graph.Span(node.Selected(sign)) is not { } span) continue;
                var atA = span.NodeA == node.Id;
                var along = atA ? RailModels.PieceLength * 0.5f : span.Length - RailModels.PieceLength * 0.5f;
                var model = Oriented(span.Curve.DirectionAt(along), span.Curve.PointAt(along) + new Vector3(0f, 0.02f, 0f), 1.05f);
                Add(_piece!, _newSkin, model, viewProj, light, SwitchWay);
            }
        }
    }

    private void AddGhost(TrackPlan ghost, in Matrix4x4 viewProj)
    {
        var tint = ghost.Ok ? GhostOk : GhostRefused;
        var pieces = Build(ghost.Curve, _newSkin);
        var light = _owner.LightAt(ghost.Curve.PointAt(ghost.Curve.Length * 0.5f) + new Vector3(0f, 0.5f, 0f));
        foreach (var model in pieces.Models)
            Add(_piece!, _newSkin, Matrix4x4.CreateTranslation(0f, 0.03f, 0f) * model, viewProj, light, tint);
    }

    // The start the next click would set: a short run of track along the way it would leave in
    private void AddStart(TrackEnd start, in Matrix4x4 viewProj)
    {
        var tint = start.NodeId != 0 ? GhostOk : StartFree;
        var light = _owner.LightAt(start.Position + new Vector3(0f, 0.5f, 0f));
        for (var i = 0; i < StartPieces; i++)
        {
            var at = start.Position + start.Outward * ((i + 0.5f) * RailModels.PieceLength) + new Vector3(0f, 0.03f, 0f);
            Add(_piece!, _newSkin, Oriented(start.Outward, at, 1f), viewProj, light, tint);
        }
    }

    // --- Carts ---

    private void AddCart(Cart cart, float blend, Frustum frustum, in Matrix4x4 viewProj)
    {
        var pose = cart.PoseAt(blend);
        if (!frustum.IntersectsAABB(pose.Position - new Vector3(1f), pose.Position + new Vector3(1f, 1.5f, 1f))) return;
        var model = CartMatrix(pose);
        var light = _owner.LightAt(pose.Position + new Vector3(0f, 0.5f, 0f));
        foreach (var part in PartsOf(cart))
            Add(_cartMeshes[part], _cartSkin, model, viewProj, light, default);
    }

    private static readonly string[] PlainParts = [RailModels.BodyPart, RailModels.WheelsPart];
    private static readonly string[] ChestParts = [RailModels.BodyPart, RailModels.WheelsPart, RailModels.ChestPart];

    private static string[] PartsOf(Cart cart) => cart.Kind == CartKind.Chest ? ChestParts : PlainParts;

    // A cart's model: along its forward (pitched on a slope), rolled by its lean, its bed at its position
    private static Matrix4x4 CartMatrix((Vector3 Position, Vector3 Forward, float Lean) pose) =>
        Matrix4x4.CreateRotationX(pose.Lean) * Oriented(pose.Forward, pose.Position, 1f);

    /// <summary>The matrix that lays a model authored along +X (up +Y) along unit <paramref name="forward"/> at
    /// <paramref name="point"/>, stretched by <paramref name="stretch"/> along it.</summary>
    internal static Matrix4x4 Oriented(Vector3 forward, Vector3 point, float stretch)
    {
        var f = forward.LengthSquared() > 1e-8f ? Vector3.Normalize(forward) : Vector3.UnitX;
        var side = new Vector3(-f.Z, 0f, f.X);
        side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : Vector3.UnitZ;
        var up = Vector3.Normalize(Vector3.Cross(side, f));
        var x = f * stretch;
        return new Matrix4x4(
            x.X, x.Y, x.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            side.X, side.Y, side.Z, 0f,
            point.X, point.Y, point.Z, 1f);
    }

    // --- Drawing ---

    private void Add(Mesh mesh, uint skin, in Matrix4x4 model, in Matrix4x4 viewProj, EntityLightSample light, Vector4 tint) =>
        _batch.Add(mesh, skin, glows: false, new EntityInstance
        {
            Model = model, Mvp = model * viewProj, LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f),
            StatusTint = tint,
        });

    private void Draw()
    {
        if (_batch.GroupCount == 0) return;
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror: false);
        _owner.SetInstanced(true);
        _owner.SetDrawEmissive(false);
        for (var i = 0; i < _batch.GroupCount; i++)
        {
            _owner.Units.BindUnit(0, TextureTarget.Texture2DArray, _batch.StateOf(i).Texture);
            _batch.DrawGroup(i, _owner.EntityInstances);
        }
        _owner.SetInstanced(false);
        _batch.Clear();
        _owner.BindEntityTextures(mirror: false);
    }

    /// <summary>Frees the meshes and the skins.</summary>
    public void Dispose()
    {
        _piece?.Dispose();
        foreach (var mesh in _cartMeshes.Values)
            mesh.Dispose();
        foreach (var skin in (ReadOnlySpan<uint>)[_newSkin, _oldSkin, _cartSkin])
            if (skin != 0)
                _gl.DeleteTexture(skin);
    }
}
