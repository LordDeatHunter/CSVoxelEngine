using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The gas one alembic's glass shows, easing toward what it holds so nothing jumps (GL-free; the arcana works pass keeps
/// one per alembic): each drawn layer's linear color and its bottom and top close on the target layer of the same place
/// with a frame-rate independent exponential ease of <see cref="ArcanaWorksConfig.GasEaseSeconds"/>, so a stir that
/// fuses or destroys gases, a layer taking another's place or a new aspect arriving blends over a fraction of a second.
/// A new layer grows from nothing at its bottom in the color of the layer under it, so the column's top fades into the
/// new gas; a layer gone shrinks into the column's top and is dropped once flat. The first target snaps: a freshly
/// loaded or newly seen alembic shows its true gas at once. Colors blend in linear space, so a blend never muddies.
/// </summary>
public sealed class GasLayerEase
{
    /// <summary>One drawn layer: linear color and the heights of its bottom and top.</summary>
    public readonly record struct Layer(Vector3 Color, float Bottom, float Top);

    private const float Flat = 0.0005f;

    private readonly List<Layer> _shown = [];
    private bool _seeded;

    /// <summary>The layers to draw, bottom first.</summary>
    public IReadOnlyList<Layer> Layers => _shown;

    /// <summary>Eases the drawn layers <paramref name="seconds"/> toward <paramref name="target"/> (bottom first).</summary>
    public void Update(IReadOnlyList<Layer> target, float seconds)
    {
        if (!_seeded)
        {
            _shown.Clear();
            _shown.AddRange(target);
            _seeded = true;
            return;
        }
        var k = 1f - MathF.Exp(-MathF.Max(0f, seconds) / ArcanaWorksConfig.GasEaseSeconds);
        var columnTop = target.Count > 0 ? target[^1].Top : _shown.Count > 0 ? _shown[0].Bottom : 0f;
        for (var i = 0; i < Math.Max(target.Count, _shown.Count); i++)
        {
            if (i >= _shown.Count)
            {
                var under = i > 0 ? _shown[i - 1].Color : target[i].Color;
                var at = i > 0 ? _shown[i - 1].Top : target[i].Bottom;
                _shown.Add(new Layer(under, at, at));
            }
            var from = _shown[i];
            var to = i < target.Count ? target[i] : new Layer(from.Color, columnTop, columnTop);
            _shown[i] = new Layer(Vector3.Lerp(from.Color, to.Color, k), from.Bottom + (to.Bottom - from.Bottom) * k,
                from.Top + (to.Top - from.Top) * k);
        }
        while (_shown.Count > target.Count && _shown[^1].Top - _shown[^1].Bottom < Flat)
            _shown.RemoveAt(_shown.Count - 1);
    }
}
