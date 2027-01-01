using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.UI;

namespace VoxelEngine.DevStudio.Machines;

/// <summary>
/// Draws the block a <see cref="MachinePreviewState"/> shows, standing on the origin: what stands still as its chunk meshes
/// it (the shape's pre-turned model, an upper half over it), each moving part posed by
/// <see cref="MachinePreviewState.PartMatrix"/>, a lit hearth's embers, and an arcana work's gas or orb through the game's
/// own <see cref="ArcanaGasQuads"/>. Draws with <see cref="DebugSceneRenderer"/>'s program; owns its meshes. Render thread
/// only.
/// </summary>
internal sealed class MachineSceneRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly DebugSceneRenderer _scene;
    // The meshes of the shown block and shape: what stands still, its upper half, and one mesh a moving part
    private (BlockType Type, int Shape)? _shown;
    private Mesh? _body;
    private Mesh? _upper;
    private Mesh?[] _parts = [];
    // Built when a lit hearth and an arcana work are first shown
    private Mesh? _ember;
    private SpriteQuadBatch? _batch;
    private ArcanaGasQuads? _gas;

    internal MachineSceneRenderer(GL gl, DebugSceneRenderer scene)
    {
        _gl = gl;
        _scene = scene;
    }

    /// <summary>Draws <paramref name="state"/>'s block into the scene the caller began.</summary>
    internal void Draw(MachinePreviewState state, in Matrix4x4 viewProj, Vector3 eye)
    {
        if (state.Selected is not { BakedModel: { } authored } type || state.ShownModel is not { } shown) return;
        if (_shown != (type, state.Shape))
        {
            DisposeMeshes();
            _shown = (type, state.Shape);
            _body = PartMesh(shown.Quads, -1);
            _upper = state.UpperModel is { } upper ? PartMesh(upper.Quads, -1) : null;
            _parts = new Mesh?[authored.Parts.Length];
            for (var i = 0; i < _parts.Length; i++) _parts[i] = PartMesh(authored.Quads, i);
        }

        _scene.BindWorldTextures();
        var corner = state.OwnCell + new Vector3(-state.Size.X * 0.5f, state.Lift, -state.Size.Z * 0.5f);
        var stand = Matrix4x4.CreateTranslation(corner);
        if (_body != null) _scene.Draw(_body, stand, viewProj);
        for (var i = 0; i < _parts.Length; i++)
            if (_parts[i] is { } part)
                _scene.Draw(part, state.PartMatrix(i) * stand, viewProj);
        DrawEmbers(state.Embers, stand, viewProj);

        // The glass's opaque frame, what it holds, then its see-through panes over that
        var raised = Matrix4x4.CreateTranslation(corner + Vector3.UnitY);
        if (_upper != null) _scene.Draw(_upper, raised, viewProj);
        if (state.Work is { } work) DrawWork(work, corner, viewProj, eye);
        if (_upper != null) _scene.DrawBlended(_upper, raised, viewProj);
    }

    private void DrawEmbers(IReadOnlyList<EmberBed> beds, in Matrix4x4 stand, in Matrix4x4 viewProj)
    {
        if (beds.Count == 0) return;
        _ember ??= Primitives.CreateFlatQuad(_gl, Rgba.White, UvRect.Tile(TextureAtlas.TileOf("ember_bed")));
        foreach (var bed in beds)
        {
            var (columns, rows) = KilnRenderer.EmberGrid(bed.Size);
            for (var row = 0; row < rows; row++)
            for (var column = 0; column < columns; column++)
                _scene.DrawSelfLit(_ember, KilnRenderer.EmberTile(bed.Center, bed.Size, bed.Yaw, column, row) * stand,
                    viewProj, bed.Alpha);
        }
    }

    // The gas layers or the orb with its fill, as the game's ArcanaWorksPass draws them
    private void DrawWork(ArcanaWorkPreview work, Vector3 corner, in Matrix4x4 viewProj, Vector3 eye)
    {
        _batch ??= new SpriteQuadBatch(_gl, owner: null);
        _gas ??= new ArcanaGasQuads(_gl, _batch, linearOutput: false);
        if (work.Orb is var (tier, aspect, amount))
        {
            var filled = aspect != null && amount >= OrbItem.Capacity(tier);
            var orb = filled ? OrbItem.Filled(new ArcanaOrb(aspect!, tier)) : OrbItem.Empty(tier);
            var model = ArcanaGasQuads.OrbModel(corner, eye);
            if (InventoryOrbLedger.IdOf(orb) is { } id) _scene.DrawItem(id, model, viewProj);
            if (!filled && aspect != null) _gas.AddFill(model, tier, aspect, amount);
        }
        _gas.AddColumn(corner, work.Layers, work.Angle, work.Seconds);
        _batch.Flush(viewProj, eye, _gas.Texture);
        _scene.ResumeWorld();
    }

    // The quads of one part (-1: the standing ones) as a mesh in the model's own space, or null for none
    private Mesh? PartMesh(BakedQuad[] quads, int part)
    {
        var own = Array.FindAll(quads, q => q.Part == part);
        return own.Length == 0 ? null : Primitives.CreateBlockModel(_gl, own, center: Vector3.Zero);
    }

    private void DisposeMeshes()
    {
        _body?.Dispose();
        _upper?.Dispose();
        foreach (var mesh in _parts) mesh?.Dispose();
        _body = _upper = null;
        _parts = [];
    }

    public void Dispose()
    {
        DisposeMeshes();
        _ember?.Dispose();
        _gas?.Dispose();
        _batch?.Dispose();
    }
}
