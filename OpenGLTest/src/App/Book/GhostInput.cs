using VoxelEngine.Audio;
using VoxelEngine.Magic.Book;

namespace VoxelEngine.App.Book;

/// <summary>
/// The right button's side of the structure a held book shows in the world (<see cref="World.Ghost"/>): while its corner is
/// still to be picked, the outline follows the block looked at and a press on that block fixes it there. That press is the
/// outline's alone until it is let go: it neither scans nor opens the book, and nothing in the other hand uses or places
/// with it. Main thread only.
/// </summary>
internal sealed class GhostInput
{
    private bool _wasDown;

    /// <summary>Whether the button now down fixed an outline, so nothing else may act on it.</summary>
    internal bool HoldsButton { get; private set; }

    /// <summary>Every playing frame, with the right button as the world's hands see it.</summary>
    internal void Update(World w, bool rightHeld)
    {
        var pressed = rightHeld && !_wasDown;
        _wasDown = rightHeld;
        if (!rightHeld) HoldsButton = false;
        if (!w.Ghost.IsPending || !HeldBook.IsAnyInHands(w.Inventory)) return;
        var player = w.LocalPlayer.LocalContext();
        var looksAtBlock = player.Raycast(World.InteractionReach, w.GetChunkManager(), out var hit, out _);
        w.Ghost.Follow(looksAtBlock ? hit.BlockCell() : null, player.Forward);
        if (!pressed || !w.Ghost.Fix()) return;
        HoldsButton = true;
        Program.PlayUi(SfxLibrary.UiPressGroup);
    }
}
