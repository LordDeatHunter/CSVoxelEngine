namespace VoxelEngine.UI.Menus;

/// <summary>Per-open state of the settings page: the tab shown (an index into <see cref="SettingsRows.Tabs"/>) and the
/// slider being dragged (an index into <see cref="SettingsRows.All"/>).</summary>
public sealed class SettingsMenuView
{
    public int Tab { get; set; }
    public int? DragRow { get; set; }
    /// <summary>The popup over the page, null while there is none.</summary>
    public RestartPrompt? Prompt { get; set; }
}
