namespace VoxelEngine.UI.Menus;

/// <summary>Per-open state of the settings page: the slider being dragged (an index into
/// <see cref="SettingsRows.All"/>).</summary>
public sealed class SettingsMenuView
{
    public int? DragRow { get; set; }
}
