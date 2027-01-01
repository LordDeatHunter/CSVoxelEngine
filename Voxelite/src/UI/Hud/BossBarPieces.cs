using System;
using System.Collections.Generic;

namespace VoxelEngine.UI.Hud;

/// <summary>One bar of the boss bar: where it starts from the whole bar's left edge, how wide it is and how much of it is
/// filled (0..1).</summary>
public readonly record struct BossBarPiece(float X, float Width, float Fill);

/// <summary>
/// Which bars the boss bar shows and how wide, from one frame to the next. The shown values ease toward the real ones. A
/// pool of a boss with several (<see cref="BossBarState.Parts"/>) loses its bar once it has drained to nothing: the bar
/// shrinks away while the others grow to share the width, and grows back if the pool is healed. A boss that was not on the
/// bar the frame before starts as it is, with nothing easing. A boss with one pool always keeps its bar.
/// </summary>
public sealed class BossBarPieces
{
    private readonly List<BossBarPiece> _pieces = [];
    private object? _boss;
    private float[] _fill = [];
    // How much of its place each part's bar still has: 1 whole, 0 gone
    private float[] _presence = [];

    /// <summary>Forgets the boss shown, so the next <see cref="Step"/> starts fresh.</summary>
    public void Reset()
    {
        _boss = null;
        _fill = [];
        _presence = [];
    }

    /// <summary>Moves on by <paramref name="dt"/> seconds toward <paramref name="state"/> and returns the bars to draw, left
    /// to right in the parts' order, filling <paramref name="width"/> with <paramref name="gap"/> between them.</summary>
    public IReadOnlyList<BossBarPiece> Step(BossBarState state, float dt, float width, float gap)
    {
        var parts = state.Parts;
        var count = parts?.Count ?? 1;
        var fresh = !ReferenceEquals(_boss, state.Boss) || _fill.Length != count;
        if (fresh)
        {
            _boss = state.Boss;
            _fill = new float[count];
            _presence = new float[count];
        }
        for (var i = 0; i < count; i++)
        {
            var target = parts?[i] ?? state.Share;
            var stays = parts == null || target > 0f;
            if (fresh)
            {
                _fill[i] = target;
                _presence[i] = stays ? 1f : 0f;
                continue;
            }
            _fill[i] = MathUtils.Damp(_fill[i], target, HudConfig.BarDampRate, dt);
            var step = dt / HudConfig.BossBarPartLeaveSeconds;
            if (stays)
                _presence[i] = MathF.Min(1f, _presence[i] + step);
            else if (_fill[i] <= HudConfig.BossBarDrainedShare)
                _presence[i] = MathF.Max(0f, _presence[i] - step);
        }
        return Lay(width, gap);
    }

    // Each bar's width and the gap before it go by its weight, so both close smoothly as it leaves
    private List<BossBarPiece> Lay(float width, float gap)
    {
        _pieces.Clear();
        var weights = 0f;
        var gaps = 0f;
        foreach (var presence in _presence)
        {
            var weight = MathUtils.SmoothStep(presence);
            gaps += gap * weight * MathF.Min(1f, weights);
            weights += weight;
        }
        var x = 0f;
        var before = 0f;
        for (var i = 0; i < _presence.Length; i++)
        {
            var weight = MathUtils.SmoothStep(_presence[i]);
            if (weight <= 0f)
                continue;
            x += gap * weight * MathF.Min(1f, before);
            var own = (width - gaps) * weight / weights;
            _pieces.Add(new BossBarPiece(x, own, _fill[i]));
            x += own;
            before += weight;
        }
        return _pieces;
    }
}
