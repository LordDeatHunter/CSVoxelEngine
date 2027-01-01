using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Map.Markers;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.CompassPanel;

/// <summary>The compass's panel, GL-free: one row per kind of icon the HUD compass can show, each a switch over
/// <see cref="GameSettings.HiddenCompassKinds"/>. What a click does is <c>CompassPanelInput</c>, what is drawn
/// <c>CompassPanelRenderer</c>. Main thread only.</summary>
public sealed class CompassPanelView
{
    public bool IsOpen { get; private set; }

    /// <summary>The rows, listed anew on each <see cref="Open"/>.</summary>
    public IReadOnlyList<CompassKind> Kinds { get; private set; } = [];

    public PanelTransition Transition { get; } = new();

    public void Open()
    {
        Kinds = CompassKinds.All();
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    /// <summary>A click at <paramref name="point"/>: a row flips its kind's switch, a miss of the whole panel closes it. True
    /// when a switch flipped.</summary>
    public bool Click(Vector2 point, Vector2 canvas)
    {
        if (CompassPanelLayout.RowAt(point, canvas, Kinds.Count) is { } row)
        {
            GameSettings.ToggleCompassKind(Kinds[row].Key);
            return true;
        }
        if (!CompassPanelLayout.Panel(canvas, Kinds.Count).Contains(point)) Close();
        return false;
    }
}
