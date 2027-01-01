using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Graphics;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// Draws the pieces of the blocks that just broke (<see cref="CrumblePool"/>). A break's geometry is uploaded once, the
/// first time it is drawn, and freed with its last piece; each piece is one instanced draw of its own run of it, lit where
/// it is. Pieces of glass and ice go last, blended over the rest. Render thread only.
/// </summary>
internal sealed class CrumblePasses(GL gl, RenderManager owner)
{
    private readonly Dictionary<CrumbleBurst, Mesh> _meshes = [];
    private readonly List<CrumbleBurst> _gone = [];
    private readonly List<(CrumblePiece Piece, Mesh Mesh, float Distance)> _shells = [];
    private readonly List<(CrumblePiece Piece, Mesh Mesh, float Distance)> _volumes = [];
    private readonly int _locAlphaCutoff = owner.WorldShader.GetUniformLocation("uAlphaCutoff");

    internal void Render(Camera camera, IReadOnlyList<CrumbleBurst> bursts)
    {
        FreeGone(bursts);
        if (bursts.Count == 0) return;

        owner.WorldShader.Use();
        owner.BindEntityTextures(mirror: false);
        owner.SetInstanced(true);
        var viewProj = camera.GetViewProjection();
        foreach (var burst in bursts)
        {
            var mesh = MeshOf(burst);
            foreach (var piece in burst.Pieces)
            {
                if (piece.Body == PieceBody.Opaque)
                {
                    Draw(piece, mesh, viewProj);
                    continue;
                }
                var distance = Vector3.DistanceSquared(piece.Box.Center, camera.RenderEye);
                (piece.Body == PieceBody.Shell ? _shells : _volumes).Add((piece, mesh, distance));
            }
        }
        if (_shells.Count + _volumes.Count > 0) DrawSeeThrough(viewProj);
        owner.SetInstanced(false);
    }

    private void DrawSeeThrough(in Matrix4x4 viewProj)
    {
        // Glass's faint body blends instead of being cut out
        owner.WorldShader.SetUniform(_locAlphaCutoff, 0f);
        gl.Enable(EnableCap.Blend);
        gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

        // Lumps from the nearest on, so only their near sides show and a block of them looks as whole as it did; shards
        // from the farthest on, each its far sheets first
        _volumes.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        foreach (var (piece, mesh, _) in _volumes) Draw(piece, mesh, viewProj);
        _shells.Sort((a, b) => b.Distance.CompareTo(a.Distance));
        if (_shells.Count > 0) gl.Enable(EnableCap.CullFace);
        foreach (var (piece, mesh, _) in _shells)
        {
            gl.CullFace(TriangleFace.Front);
            Draw(piece, mesh, viewProj);
            gl.CullFace(TriangleFace.Back);
            Draw(piece, mesh, viewProj);
        }
        gl.Disable(EnableCap.CullFace);
        _volumes.Clear();
        _shells.Clear();

        gl.Disable(EnableCap.Blend);
        owner.WorldShader.SetUniform(_locAlphaCutoff, LightingConfig.AlphaCutoff);
    }

    private void Draw(CrumblePiece piece, Mesh mesh, in Matrix4x4 viewProj)
    {
        var records = owner.EntityInstances.Reserve(1, out var baseInstance);
        var model = piece.ModelMatrix;
        var light = EntityLight.SampleFragment(owner.LightSource, piece.Box.Center);
        records[0] = new EntityInstance
        {
            Model = model, Mvp = model * viewProj, LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f),
        };
        owner.SetDrawEmissive(light.Glows);
        mesh.RenderRange(piece.FirstIndex, piece.IndexCount, baseInstance);
    }

    private Mesh MeshOf(CrumbleBurst burst)
    {
        if (_meshes.TryGetValue(burst, out var mesh)) return mesh;
        return _meshes[burst] = new Mesh(gl, burst.Vertices, burst.Indices);
    }

    // Few bursts live at once, so a plain search is enough
    private void FreeGone(IReadOnlyList<CrumbleBurst> bursts)
    {
        if (_meshes.Count == 0) return;
        _gone.AddRange(_meshes.Keys);
        foreach (var burst in bursts) _gone.Remove(burst);
        foreach (var burst in _gone)
            if (_meshes.Remove(burst, out var mesh))
                mesh.Dispose();
        _gone.Clear();
    }

    /// <summary>Frees every upload.</summary>
    internal void Dispose()
    {
        foreach (var mesh in _meshes.Values) mesh.Dispose();
        _meshes.Clear();
    }
}
