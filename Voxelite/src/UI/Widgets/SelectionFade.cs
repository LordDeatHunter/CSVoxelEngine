using System;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// A list's pick highlight cross-fading from the last pick to the new one, GL-free: a pick is any nonzero key (0 is
/// no pick), and when it changes the new key's highlight eases in while the old one's eases out, both over
/// <see cref="UiConfig.SelectionFadeSeconds"/>. One per list; render thread only.
/// </summary>
public sealed class SelectionFade
{
    private long _current;
    private long _previous;
    private float _changedAt = float.NegativeInfinity;

    /// <summary>Records this frame's pick at <paramref name="timeSeconds"/>; a different key starts a cross-fade.</summary>
    public void Step(long key, float timeSeconds)
    {
        if (key == _current) return;
        _previous = _current;
        _current = key;
        _changedAt = timeSeconds;
    }

    /// <summary>How strongly the row keyed <paramref name="key"/> shows the pick highlight (0..1) at
    /// <paramref name="timeSeconds"/>.</summary>
    public float Amount(long key, float timeSeconds)
    {
        if (key == 0) return 0f;
        var t = MathUtils.EaseOutCubic(Math.Clamp((timeSeconds - _changedAt) / UiConfig.SelectionFadeSeconds, 0f, 1f));
        if (key == _current) return t;
        return key == _previous ? 1f - t : 0f;
    }

    /// <summary>The key of a list pick: a stackable id or a tool or gear instance (0 for neither).</summary>
    public static long KeyOf(ushort id, int instance) => instance != 0 ? instance : id == 0 ? 0 : -(long)id;
}
