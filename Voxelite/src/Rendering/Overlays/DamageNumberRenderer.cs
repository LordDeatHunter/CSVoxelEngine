using System;
using System.Globalization;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// Draws the floating damage numbers (<see cref="DamageNumberPool"/>) as world-space text
/// (<see cref="WorldTextBatch"/>), far numbers first, right after the healthbars. Main thread only.
/// </summary>
public sealed class DamageNumberRenderer : IDisposable
{
    // Digits drawn per number; a longer amount is cut (no hit comes near it)
    private const int MaxGlyphs = 4;

    // Amounts with a cached string; anything larger is formatted on the spot
    private const int CachedTexts = 1000;

    private static readonly Rgba Face = WorldTextBatch.Face(new Vector3(255f, 236f, 150f) / 255f);

    private readonly WorldTextBatch _texts;
    private readonly string?[] _amounts = new string?[CachedTexts];
    private readonly float[] _depths = new float[MobConfig.DamageNumberCapacity];
    private readonly int[] _order = new int[MobConfig.DamageNumberCapacity];

    public DamageNumberRenderer(GL gl, BitmapFont font) =>
        _texts = new WorldTextBatch(gl, font, MobConfig.DamageNumberCapacity, MaxGlyphs);

    /// <summary>Draws every active number of <paramref name="pool"/>; nothing when it is empty.</summary>
    public void Render(DamageNumberPool pool, Matrix4x4 viewProj, Vector3 cameraPos, Vector3 forward,
        Vector3 fogColor, float fogNear, float fogFar)
    {
        if (pool.Count == 0) return;
        var items = pool.Items;

        // Far to near, so nearer numbers blend over farther ones
        var count = 0;
        for (var i = 0; i < items.Length && count < _order.Length; i++)
        {
            if (!items[i].Active) continue;
            _depths[count] = -Vector3.DistanceSquared(DamageNumberPool.PositionOf(items[i]), cameraPos);
            _order[count] = i;
            count++;
        }
        if (count == 0) return;
        Array.Sort(_depths, _order, 0, count);

        _texts.Begin(forward);
        for (var n = 0; n < count; n++)
        {
            var number = items[_order[n]];
            _texts.Add(TextFor(number.Amount), DamageNumberPool.PositionOf(number),
                MobConfig.DamageNumberCapHeightBlocks * DamageNumberPool.ScaleOf(number), Face, DamageNumberPool.AlphaOf(number));
        }
        _texts.Draw(viewProj, cameraPos, fogColor, fogNear, fogFar);
    }

    private string TextFor(int amount)
    {
        if (amount < 0 || amount >= CachedTexts)
            return amount.ToString(CultureInfo.InvariantCulture);
        return _amounts[amount] ??= amount.ToString(CultureInfo.InvariantCulture);
    }

    public void Dispose() => _texts.Dispose();
}
