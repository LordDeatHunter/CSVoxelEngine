namespace VoxelEngine.UI.Menus.Character;

/// <summary>What a point of the character page is on.</summary>
public enum CharacterHitKind
{
    None,
    /// <summary>The live preview: a drag turns it, the wheel zooms it.</summary>
    Preview,
    Category,
    Tile,
    /// <summary>A button of a row over the tiles (<see cref="CharacterChoice"/>).</summary>
    BodyType,
    Bust,
    EyewearSide,
    EyeColors,
    ClosedEye,
    /// <summary>The part of the body whose scars are listed.</summary>
    ScarRegion,
    Scrollbar,
    /// <summary>A part of the color picker (<see cref="CharacterHit.Part"/>).</summary>
    Picker,
    /// <summary>One of the two tabs over the picker: the piece (0) or its accent (1).</summary>
    Part,
    /// <summary>The button that gives a piece its own colors back.</summary>
    DefaultColor,
    /// <summary>The button that takes every scar off.</summary>
    ClearScars,
    Randomize,
    Reset,
    Save,
    Back,
    /// <summary>The unsaved-changes popup's two buttons.</summary>
    Discard,
    KeepEditing,
}
