using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Dungeons;

/// <summary>Where everything on the dungeon strip goes (<see cref="DungeonStripLayout.Plan"/>); what the readout does not
/// have is null.</summary>
/// <param name="Panel">The whole strip.</param>
/// <param name="Emblem">The well of the dungeon's emblem.</param>
/// <param name="TextLeft">Where the name, and the place under it, start.</param>
/// <param name="TitleY">The middle of the name's line.</param>
/// <param name="LineY">The middle of the line under it.</param>
/// <param name="Main">The row of what there is to clear.</param>
/// <param name="Extra">The row of what else counts.</param>
/// <param name="Key">The key; its count starts right of it.</param>
/// <param name="Door">The lock of the way on.</param>
/// <param name="Boss">The boss's face.</param>
public sealed record DungeonStripPlan(UiRect Panel, UiRect Emblem, float TextLeft, float TitleY, float LineY,
    DungeonRowPlan Main, DungeonRowPlan Extra, UiRect? Key, UiRect? Door, UiRect? Boss)
{
    /// <summary>The room of the name, which a longer one is fitted to.</summary>
    public float TitleWidth => Panel.Right - UiTheme.Space.Md - TextLeft;
}
