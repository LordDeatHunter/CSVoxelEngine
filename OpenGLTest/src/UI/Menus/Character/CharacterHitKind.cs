namespace VoxelEngine.UI.Menus.Character;

/// <summary>What a point of the character page is on.</summary>
public enum CharacterHitKind
{
    None,
    /// <summary>The live preview: a drag turns it, the wheel zooms it.</summary>
    Preview,
    Category,
    Tile,
    Scrollbar,
    /// <summary>A part of the color picker (<see cref="CharacterHit.Part"/>).</summary>
    Picker,
    Randomize,
    Reset,
    Save,
    Back,
    /// <summary>The unsaved-changes popup's two buttons.</summary>
    Discard,
    KeepEditing,
}
