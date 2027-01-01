using VoxelEngine.Audio;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Magic.Book;

namespace VoxelEngine.App.Book;

/// <summary>
/// The right button's side of the structure a held book shows in the world (<see cref="World.Ghost"/>): while its corner is
/// still to be picked, the outline follows the block looked at and a press on that block fixes it there. That press is the
/// outline's alone until it is let go: it neither scans nor opens the book, and nothing in the other hand uses or places
/// with it. A big machine picked in the crafting list (<see cref="World.SiteGhost"/>) is set down by the same press, whatever
/// is in hand, and put away by the left button. Main thread only.
/// </summary>
internal sealed class GhostInput
{
    private bool _wasDown;
    private bool _leftWasDown;
    private bool _holdsLeft;

    /// <summary>Whether the button now down fixed an outline, so nothing else may act on it.</summary>
    internal bool HoldsButton { get; private set; }

    /// <summary>Every playing frame, with the right button as the world's hands see it.</summary>
    internal void Update(World w, bool rightHeld)
    {
        var pressed = rightHeld && !_wasDown;
        _wasDown = rightHeld;
        if (!rightHeld) HoldsButton = false;
        if (w.SiteGhost.Recipe is { } recipe)
        {
            AimSite(w, recipe, pressed);
            return;
        }
        if (!w.Ghost.IsPending || !HeldBook.IsAnyInHands(w.Inventory)) return;
        var player = w.LocalPlayer.LocalContext();
        var looksAtBlock = player.Raycast(World.InteractionReach, w.GetChunkManager(), out var hit, out _);
        w.Ghost.Follow(looksAtBlock ? hit.BlockCell() : null, player.Forward);
        if (!pressed || !w.Ghost.Fix()) return;
        HoldsButton = true;
        Program.PlayUi(SfxLibrary.UiPressGroup);
    }

    // The machine's ghost follows the face looked at, and a press begins its building site there
    private void AimSite(World w, CraftingRecipe recipe, bool pressed)
    {
        var player = w.LocalPlayer.LocalContext();
        var sites = w.RightClick.Site;
        var aims = player.Raycast(World.InteractionReach, w.GetChunkManager(), out var hit, out var normal);
        // A site looked at takes the press for its parts, so the frames of a bigger machine are filled between two ghosts;
        // crouched, the next is set against it
        if (aims && !player.IsSneaking && w.Stations.Sites.At(hit.BlockCell()) != null)
        {
            w.SiteGhost.Follow(null, hit, normal);
            return;
        }
        w.SiteGhost.Follow(aims ? sites.Plan(player, hit, normal, recipe) : null, hit, normal);
        if (!pressed) return;
        HoldsButton = true;
        if (!sites.TryPlace(player, w.SiteGhost, recipe)) return;
        w.LocalPlayer.PunchSwing();
        w.SiteGhost.Placed();
    }

    /// <summary>Every playing frame, with the left button as the world's hands see it: a press puts the machine's ghost
    /// away. Whether the press now down did, so nothing else may act on it.</summary>
    internal bool ClaimsLeft(World w, bool leftHeld)
    {
        var pressed = leftHeld && !_leftWasDown;
        _leftWasDown = leftHeld;
        if (!leftHeld) _holdsLeft = false;
        if (!pressed || w.SiteGhost.Recipe == null) return _holdsLeft;
        w.SiteGhost.Cancel();
        Program.PlayUi(SfxLibrary.UiCloseGroup);
        return _holdsLeft = true;
    }
}
