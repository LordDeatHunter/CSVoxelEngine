using System.Collections.Generic;
using VoxelEngine.Player.Look;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>What the character page shows: the open tab and its tiles, the look being edited and the saved one, the color
/// picker, the preview's turn and the list's scroll. Written by <see cref="CharacterController"/>; the renderer only reads
/// it and steps its easings.</summary>
public sealed class CharacterView
{
    public CharacterCategory Category { get; internal set; }

    /// <summary>The open tab's tiles.</summary>
    public IReadOnlyList<CharacterOption> Options { get; internal set; } = [];

    /// <summary>The look as it is saved.</summary>
    public PlayerLook Saved { get; internal set; } = PlayerLook.Default;

    /// <summary>The look as it is edited, which the preview wears.</summary>
    public PlayerLook Draft { get; internal set; } = PlayerLook.Default;

    /// <summary>Whether leaving now would lose something.</summary>
    public bool IsChanged => !Draft.Equals(Saved);

    /// <summary>The color of the open tab's part.</summary>
    public ColorPickerState Picker { get; } = new();

    /// <summary>Whether the hex field has the keyboard.</summary>
    public bool HexFocused { get; internal set; }

    /// <summary>The tiles' scroll offset, in canvas units.</summary>
    public SmoothScroll Scroll { get; } = new();

    public Turntable Turntable { get; } = new();

    /// <summary>Whether the popup asks what to do with unsaved changes.</summary>
    public bool IsConfirming { get; internal set; }

    /// <summary>What the pointer is dragging: the preview, the scrollbar or a part of the picker.</summary>
    public CharacterHitKind Drag { get; internal set; }

    /// <summary>Moves the easings on to <paramref name="timeSeconds"/>, once a frame.</summary>
    public void Step(float timeSeconds)
    {
        Scroll.Step(timeSeconds);
        Turntable.Step(timeSeconds, FigureShot.Tile(Category).Focus);
    }
}
