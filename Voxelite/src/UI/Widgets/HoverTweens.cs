using System;
using System.Collections.Generic;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// The eased hover of every button drawn in immediate mode, GL-free: a button is keyed by its rectangle (rounded to
/// whole canvas units), and each draw moves its value toward 1 while hovered and 0 otherwise, a full swing taking
/// <see cref="UiConfig.HoverEaseSeconds"/> unless the caller asks for its own time. A button first seen starts at rest; ones not drawn for a second are
/// forgotten. One per renderer; render thread only.
/// </summary>
public sealed class HoverTweens
{
    private const double ForgetSeconds = 1.0;
    private const int PruneAbove = 256;
    // A frame gap longer than this (a hitch, a hidden menu) never jumps a button more than a step
    private const double MaxStepSeconds = 0.1;

    private readonly Dictionary<(int, int, int, int), (float Value, double Seen)> _entries = new();

    /// <summary>The eased hover of the button at <paramref name="rect"/> at <paramref name="now"/> seconds, after
    /// moving it toward <paramref name="hot"/>, a full swing taking <paramref name="seconds"/>.</summary>
    public float Step(UiRect rect, bool hot, double now, float seconds = UiConfig.HoverEaseSeconds)
    {
        var key = ((int)MathF.Round(rect.Center.X), (int)MathF.Round(rect.Center.Y),
            (int)MathF.Round(rect.Size.X), (int)MathF.Round(rect.Size.Y));
        var value = 0f;
        if (_entries.TryGetValue(key, out var entry))
        {
            var dt = (float)Math.Clamp(now - entry.Seen, 0.0, MaxStepSeconds);
            var step = dt / seconds;
            value = hot ? MathF.Min(1f, entry.Value + step) : MathF.Max(0f, entry.Value - step);
        }
        else if (_entries.Count >= PruneAbove)
        {
            Prune(now);
        }
        _entries[key] = (value, now);
        return value;
    }

    private void Prune(double now)
    {
        var stale = new List<(int, int, int, int)>();
        foreach (var (key, entry) in _entries)
            if (now - entry.Seen > ForgetSeconds)
                stale.Add(key);
        foreach (var key in stale)
            _entries.Remove(key);
    }
}
