using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// GL-free contents and cursor of one dropdown search field: the typed query, the highlighted
/// suggestion and the suggestion list's scroll. The field owns no results — callers recompute
/// them from the query through <see cref="InventorySearch"/> each frame, so it never holds stale
/// content — and it reuses <see cref="TextFieldState"/>'s typing rules.
/// </summary>
public sealed class SearchFieldState
{
    /// <summary>Most characters the query holds.</summary>
    public const int MaxLength = 32;

    public TextFieldState Text { get; } = new(MaxLength);

    public string Query => Text.Text;

    /// <summary>True for no query, including an all-space one, which <see cref="InventorySearch"/>
    /// trims to nothing: the list then shows the tab's own rows instead of an empty result.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Text.Text);

    /// <summary>The suggestion list's eased scroll.</summary>
    public SmoothScroll Scroll { get; } = new();

    /// <summary>Canvas pixels the suggestion list is drawn scrolled by (<see cref="SmoothScroll.Shown"/>); the draw and
    /// hit-test clamp on read. Setting it jumps; the wheel eases through <see cref="Scroll"/>.</summary>
    public float ScrollOffset
    {
        get => Scroll.Shown;
        set => Scroll.JumpTo(value);
    }

    /// <summary>Index into the current suggestions, or -1 for none.</summary>
    public int Highlight { get; set; } = -1;

    public void Clear()
    {
        Text.Clear();
        ScrollOffset = 0f;
        Highlight = -1;
    }
}
