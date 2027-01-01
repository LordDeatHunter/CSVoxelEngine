using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Arcana;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The arcana works' draws in the entity pass, before the blended glass: every alembic's gas layers inside its glass, and
/// on every orb table the orb it shows (the orb's own item mesh, and while one fills its level in the aspect's color). The
/// quads are <see cref="ArcanaGasQuads"/>', drawn in one <see cref="SpriteQuadBatch"/> (an array sprite, a per-vertex layer
/// and tint, alpha discard, fog); the world program and the item meshes stay <see cref="RenderManager"/>'s. Render thread
/// only.
/// </summary>
internal sealed class ArcanaWorksPass : IDisposable
{
    private readonly RenderManager _owner;
    private readonly SpriteQuadBatch _batch;
    private readonly ArcanaGasQuads _gas;

    // The stir count each alembic showed last, and when its newest swirl began (render-side only)
    private readonly Dictionary<(int X, int Y, int Z), (int Stirs, float Start)> _swirls = new();

    // The gas each alembic shows, easing toward what its glass holds (render-side only), and the clock it last eased at
    private readonly Dictionary<(int X, int Y, int Z), GasLayerEase> _eases = new();
    private readonly List<GasLayerEase.Layer> _target = [];
    private float _lastTime = float.NaN;

    internal ArcanaWorksPass(GL gl, RenderManager owner)
    {
        _owner = owner;
        _batch = new SpriteQuadBatch(gl, owner);
        _gas = new ArcanaGasQuads(gl, _batch);
    }

    /// <summary>Draws the gas of every alembic and the orb on every orb table in view.</summary>
    internal void Render(Camera camera, ArcanaWorks works, float timeSeconds)
    {
        if (works.Alembics.All.Count == 0 && works.OrbTables.All.Count == 0) return;
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        var seconds = float.IsNaN(_lastTime) ? 0f : Math.Clamp(timeSeconds - _lastTime, 0f, 0.25f);
        _lastTime = timeSeconds;
        _batch.Clear();
        Forget(works.Alembics.All);
        foreach (var (cell, state) in works.Alembics.All)
        {
            var ease = Ease(cell, state, seconds);
            var origin = new Vector3(cell.X, cell.Y, cell.Z);
            if (ease.Layers.Count == 0 || !StationPasses.InView(frustum, origin + Vector3.UnitY)) continue;
            _gas.AddColumn(origin, ease.Layers, Swirl(cell, state.Stirs, timeSeconds), timeSeconds);
        }
        DrawOrbs(works.OrbTables, frustum, viewProj, camera.RenderEye);
        _batch.Flush(viewProj, camera.RenderEye, _gas.Texture);
    }

    // The column's turn now, starting a swirl when the alembic's stir count moved on since it was last seen
    private float Swirl((int X, int Y, int Z) cell, int stirs, float now)
    {
        if (!_swirls.TryGetValue(cell, out var seen))
        {
            _swirls[cell] = (stirs, float.NegativeInfinity);
            return 0f;
        }
        if (seen.Stirs != stirs) _swirls[cell] = seen = (stirs, now);
        return GasLayout.SwirlAngle(now - seen.Start);
    }

    // Drops the easing and swirl of alembics no longer tracked, so one standing there again starts at its true gas
    private void Forget(IReadOnlyDictionary<(int X, int Y, int Z), AlembicState> alembics)
    {
        if (_eases.Count == alembics.Count) return;
        foreach (var cell in new List<(int X, int Y, int Z)>(_eases.Keys))
            if (!alembics.ContainsKey(cell))
            {
                _eases.Remove(cell);
                _swirls.Remove(cell);
            }
    }

    // The alembic's drawn gas, eased toward its glass's layers (their aspect colors and heights) by `seconds`
    private GasLayerEase Ease((int X, int Y, int Z) cell, AlembicState state, float seconds)
    {
        if (!_eases.TryGetValue(cell, out var ease)) _eases[cell] = ease = new GasLayerEase();
        ArcanaGasQuads.LayersOf(state.Gas, _target);
        ease.Update(_target, seconds);
        return ease;
    }

    // The orb each table shows: its item mesh with the world program, and its fill level as quads for the flush
    private void DrawOrbs(OrbTableManager tables, in Frustum frustum, in Matrix4x4 viewProj, Vector3 eye)
    {
        var started = false;
        var atlasBound = true;
        foreach (var (cell, state) in tables.All)
        {
            var (tier, fill) = state.Shown;
            var origin = new Vector3(cell.X, cell.Y, cell.Z);
            if (tier == 0 || !StationPasses.InView(frustum, origin)) continue;
            var filled = fill.Aspect != null && fill.Amount >= OrbItem.Capacity(tier);
            var orb = filled ? OrbItem.Filled(new ArcanaOrb(fill.Aspect!, tier)) : OrbItem.Empty(tier);
            if (InventoryOrbLedger.IdOf(orb) is not { } id) continue;
            if (!started)
            {
                _owner.WorldShader.Use();
                _owner.BindWorldTextures();
                started = true;
            }
            var mesh = _owner.Stations.BindStationMesh(id, ref atlasBound);
            if (mesh == null) continue;
            var model = ArcanaGasQuads.OrbModel(origin, eye);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(ArcanaGasQuads.OrbCenter(origin)));
            mesh.Render();
            if (!filled && fill.Aspect != null) _gas.AddFill(model, tier, fill.Aspect, fill.Amount);
        }
    }

    public void Dispose()
    {
        _batch.Dispose();
        _gas.Dispose();
    }
}
