namespace VoxelEngine.UI.Widgets;

/// <summary>The one rule that picks an interactive widget's <see cref="WidgetState"/>, GL-free.</summary>
public static class WidgetStates
{
    /// <summary>Disabled wins over everything (a disabled widget ignores the pointer), then pressed (only while the
    /// pointer is over it), then hover.</summary>
    public static WidgetState Of(bool enabled, bool hovered, bool pressed)
    {
        if (!enabled) return WidgetState.Disabled;
        if (pressed && hovered) return WidgetState.Pressed;
        return hovered ? WidgetState.Hover : WidgetState.Normal;
    }
}
