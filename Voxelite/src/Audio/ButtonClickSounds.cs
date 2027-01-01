namespace VoxelEngine.Audio;

/// <summary>
/// The two halves of a click on a UI button: <see cref="SfxLibrary.UiPressGroup"/> when the mouse button goes down
/// on one and <see cref="SfxLibrary.UiReleaseGroup"/> (the same clip reversed) when it comes back up. A button that
/// went down comes up wherever the pointer has wandered since, and a release that lands on a button is heard even
/// when the press began beside it, because the buttons act on the release. GL-free and device-free.
/// </summary>
public sealed class ButtonClickSounds
{
    private bool _held;

    /// <summary>The mouse button went down; <paramref name="onButton"/> is whether the pointer is on something the
    /// UI answers to. Returns the group to play, null for a press on nothing.</summary>
    public string? Press(bool onButton)
    {
        _held = onButton;
        return onButton ? SfxLibrary.UiPressGroup : null;
    }

    /// <summary>The mouse button came up; returns the group to play, null when neither end of the click touched a
    /// button.</summary>
    public string? Release(bool onButton)
    {
        var wasHeld = _held;
        _held = false;
        return wasHeld || onButton ? SfxLibrary.UiReleaseGroup : null;
    }
}
