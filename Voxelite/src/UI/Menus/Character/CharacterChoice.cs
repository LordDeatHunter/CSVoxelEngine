namespace VoxelEngine.UI.Menus.Character;

/// <summary>A row of buttons over a tab's tiles of which one is on.</summary>
/// <param name="Kind">What a click on one of them is; the hit's index is the button's.</param>
/// <param name="Heading">What stands before the buttons, or null.</param>
/// <param name="Picked">The button that is on.</param>
/// <param name="IsOpen">Whether there is anything to pick for the style worn; else the row only keeps its place.</param>
public readonly record struct CharacterChoice(CharacterHitKind Kind, string? Heading, string[] Labels, int Picked, bool IsOpen = true);
