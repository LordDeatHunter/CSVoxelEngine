using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>
/// The blocks a fixed structure still wants (<see cref="GhostLook.Block"/>) as one translucent body, drawn with the world
/// program. They are meshed on a worker, again only when the set of them changes (<see cref="GhostBlockGeometry"/>), and
/// drawn in two sweeps, depth and then color, so each pixel shows the nearest ghost face alone. Render thread only.
/// </summary>
internal sealed class GhostBlocks(GL gl, RenderManager owner) : IDisposable
{
    // sRGB-authored, decoded once: the world program blends in linear light
    private static readonly Vector3 OwnColor = ColorSpace.SrgbToLinear(HudConfig.GhostBlockColor);

    // The cells wanted this frame, and those the last build was asked for
    private readonly List<TreeCell> _cells = [];
    private List<TreeCell> _asked = [];
    private Task<(List<Vertex> Vertices, List<uint> Indices)>? _pending;
    private Vector3 _pendingOrigin;
    private Mesh? _mesh;
    private Vector3 _origin;

    /// <summary>Keeps the mesh in step with <paramref name="spots"/>, the structure at <paramref name="corner"/>; false
    /// while there is no mesh of it to draw.</summary>
    internal bool Update(List<GhostSpot> spots, (int X, int Y, int Z) corner, IColumnSource columns)
    {
        _cells.Clear();
        foreach (var spot in spots)
            if (spot.Look == GhostLook.Block)
                _cells.Add(new TreeCell(spot.Cell.X, spot.Cell.Y, spot.Cell.Z, spot.Wanted, 0));
        TakeBuilt();
        var origin = new Vector3(corner.X, corner.Y, corner.Z);
        if (_pending == null && !CollectionsMarshal.AsSpan(_cells).SequenceEqual(CollectionsMarshal.AsSpan(_asked)))
            Ask(origin, columns);
        return _cells.Count > 0 && _mesh != null && _origin == origin;
    }

    private void Ask(Vector3 origin, IColumnSource columns)
    {
        if (_cells.Count == 0)
        {
            _asked = [];
            Drop();
            return;
        }
        if (!EntOak.HasColumns(_cells, columns)) return;
        List<TreeCell> cells = [.. _cells];
        _asked = cells;
        _pendingOrigin = origin;
        _pending = Task.Run(() => GhostBlockGeometry.Build(cells, origin, columns));
    }

    private void TakeBuilt()
    {
        if (_pending is not { IsCompleted: true } built) return;
        _pending = null;
        Drop();
        if (!built.IsCompletedSuccessfully)
        {
            Log.WriteLine($"[ghost] the mesh of a shown structure failed: {built.Exception?.GetBaseException()}");
            return;
        }
        var (vertices, indices) = built.Result;
        if (indices.Count == 0) return;
        _mesh = new Mesh(gl, CollectionsMarshal.AsSpan(vertices), CollectionsMarshal.AsSpan(indices));
        _origin = _pendingOrigin;
    }

    /// <summary>Draws the mesh <see cref="Update"/> found ready. It writes its depth, so it goes after everything that
    /// may show through it.</summary>
    internal void Draw(Camera camera)
    {
        if (_mesh == null) return;
        var viewProj = camera.GetViewProjection();
        var model = Matrix4x4.CreateTranslation(_origin);
        if (!new Frustum(viewProj).MayDraw(model, _mesh.BoundsMin, _mesh.BoundsMax)) return;

        owner.WorldShader.Use();
        owner.BindWorldTextures();
        owner.SetDrawUniforms(model, model * viewProj, HudConfig.GhostBlockOpacity, Light());
        // A share of it in a pale color no light touches, so it neither goes black at night nor passes for a real block. The
        // eye adaptation brightens the finished frame in the dark; divided out, that share stays the same there
        owner.SetDrawFilter(new Vector4(OwnColor / owner.Lighting.EyeExposure, HudConfig.GhostBlockOwnLight), 1f);
        gl.Enable(EnableCap.DepthTest);
        gl.Enable(EnableCap.CullFace);
        gl.CullFace(TriangleFace.Back);

        gl.ColorMask(false, false, false, false);
        gl.DepthMask(true);
        _mesh.Render();

        // The global depth function lets an equal depth through, so exactly the nearest faces blend
        gl.ColorMask(true, true, true, true);
        gl.DepthMask(false);
        gl.Enable(EnableCap.Blend);
        gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _mesh.Render();

        gl.DepthMask(true);
        gl.Disable(EnableCap.CullFace);
        gl.BindVertexArray(0);
        owner.SetDrawFilter(Vector4.Zero, 1f);
    }

    // One light for all of them: the brightest any of their cells has, and never less than the floor
    private EntityLightSample Light()
    {
        var sun = 0f;
        var block = HudConfig.GhostBlockLightFloor;
        byte tint = 0;
        foreach (var cell in _cells)
        {
            var light = owner.LightAt(new Vector3(cell.X, cell.Y, cell.Z) + new Vector3(0.5f));
            sun = MathF.Max(sun, light.Sun);
            if (light.Block <= block) continue;
            block = light.Block;
            tint = light.Tint;
        }
        return new EntityLightSample(sun, block, tint);
    }

    private void Drop()
    {
        _mesh?.Dispose();
        _mesh = null;
    }

    /// <summary>Frees the mesh.</summary>
    public void Dispose() => Drop();
}
