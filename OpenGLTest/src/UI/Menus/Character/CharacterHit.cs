using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>What a point of the character page is on, with the tab, tile, choice or preset it names (-1 for anything else).</summary>
public readonly record struct CharacterHit(CharacterHitKind Kind, int Index = -1, ColorPickerPart Part = ColorPickerPart.None)
{
    /// <summary>Whether a click there does something (the preview only turns), which is what the click sounds answer to.</summary>
    public bool IsButton => Kind is not (CharacterHitKind.None or CharacterHitKind.Preview);
}
