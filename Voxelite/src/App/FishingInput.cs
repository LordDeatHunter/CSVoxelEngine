using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.Fishing;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.App;

/// <summary>
/// The fishing rod in hand. A right press with the rod claims the click from every block: crouched it opens the bait menu
/// (<see cref="Menu"/>, where a card puts that bait on the hook and TAKE OFF bares it, <see cref="RodBaiting.Apply"/>);
/// with a lure out it reels it in; otherwise holding winds the rod up (the throw-charge pose) and letting go casts at the
/// charge (<see cref="FishingCast"/>). While a fish is on (<see cref="Reeling"/>) the mouse buttons drive the reel
/// minigame instead of breaking or using blocks. In singleplayer every action runs on the world's
/// <see cref="FishingManager"/>; connected, it goes to the server as an intent (the bait pick predicted here) and the
/// server's lures and bar come back. Owned by <see cref="GameplayInput"/>; main thread only.
/// </summary>
internal sealed class FishingInput(InputManager inputManager, RenderManager renderManager, ClientSession session)
{
    private float _chargeSeconds;
    private bool _sentLeft;
    private bool _sentRight;

    /// <summary>The bait menu's state, which the UI pass draws.</summary>
    internal BaitMenuView Menu { get; } = new();

    /// <summary>Whether the bait menu is up (it owns the mouse while it is).</summary>
    internal bool MenuOpen => Menu.IsOpen;

    /// <summary>Whether the rod is being wound up for a cast.</summary>
    internal bool IsCharging { get; private set; }

    /// <summary>Whether the local player's reel minigame runs: its mouse buttons drive the bar.</summary>
    internal static bool Reeling(World w) => w.Angling.LocalBar is { Outcome: FishingOutcome.Playing };

    /// <summary>Whether the main hand holds a fishing rod (it then claims every right-click).</summary>
    internal static bool HoldsRod(World w) => RodBait.HeldRod(w.Inventory) != null;

    /// <summary>A fresh right press with the rod in hand: the bait menu when crouched, else a reel when a lure is out,
    /// else the wind-up starts.</summary>
    internal void Press(World w)
    {
        if (!w.IsPlaying || !HoldsRod(w)) return;
        if (w.Camera.IsSneaking)
        {
            OpenMenu(w);
            return;
        }
        if (AnglerLook.Of(w.Angling.LocalAnglerId, w.Angling.Lures, 0).Lure != null)
        {
            Reel(w);
            return;
        }
        IsCharging = true;
        _chargeSeconds = 0f;
        w.Player.StartThrowCharge();
    }

    /// <summary>One frame of holding the wind-up; it drops if the rod left the hand.</summary>
    internal void UpdateCharge(World w, float deltaTime)
    {
        if (!IsCharging) return;
        if (!HoldsRod(w))
        {
            CancelCharge(w);
            return;
        }
        _chargeSeconds += deltaTime;
        w.Player.UpdateThrowCharge(FishingCast.ChargeOf(_chargeSeconds));
    }

    /// <summary>Lets the wind-up go: a long enough one casts.</summary>
    internal void ReleaseCharge(World w)
    {
        if (!IsCharging) return;
        IsCharging = false;
        var charge = FishingCast.ChargeOf(_chargeSeconds);
        if (!FishingCast.Casts(charge) || !Cast(w, charge))
        {
            w.Player.CancelThrowCharge();
            return;
        }
        w.Camera.NotifyPlayerAction();
        w.Player.ReleaseThrow(charge);
    }

    /// <summary>Drops the wind-up without casting (a menu or the chat took the button).</summary>
    internal void CancelCharge(World w)
    {
        if (!IsCharging) return;
        IsCharging = false;
        w.Player.CancelThrowCharge();
    }

    /// <summary>The cast at <paramref name="charge"/>, the scenario seam: the world's own in singleplayer, the server's
    /// connected (sent, so it counts as cast).</summary>
    internal bool Cast(World w, float charge)
    {
        if (session.Client != null)
        {
            w.Intents.RaiseIntent(WorldIntent.FishCast(w.Camera.AimEye, w.Camera.ViewDirection, charge));
            return true;
        }
        return w.Fishing.Cast(w.LocalPlayer.LocalContext(), charge, w.GetChunkManager());
    }

    private void Reel(World w)
    {
        if (session.Client != null)
        {
            w.Intents.RaiseIntent(WorldIntent.FishReel(w.Camera.AimEye, w.Camera.ViewDirection));
            return;
        }
        w.Fishing.Reel(w.LocalPlayer.LocalContext());
    }

    /// <summary>The reel minigame's buttons this frame, passed on when they change: to the world's game in singleplayer,
    /// to the server connected.</summary>
    internal void UpdateReel(World w, bool left, bool right)
    {
        if (left == _sentLeft && right == _sentRight) return;
        _sentLeft = left;
        _sentRight = right;
        if (session.Client == null) w.Fishing.SetInput(w.Angling.LocalAnglerId, left, right);
        else w.Intents.RaiseIntent(WorldIntent.FishInput(w.Camera.AimEye, w.Camera.ViewDirection, left, right));
    }

    /// <summary>No fight runs: the next one starts from released buttons, as the game does.</summary>
    internal void ResetReel()
    {
        _sentLeft = false;
        _sentRight = false;
    }

    /// <summary>Opens the bait menu for the rod in hand.</summary>
    internal void OpenMenu(World w)
    {
        if (!w.IsPlaying || !HoldsRod(w)) return;
        Menu.Open();
        Capture(w, true);
        Update(w);
    }

    /// <summary>Closes the bait menu; <paramref name="recapture"/> false leaves the cursor to whatever takes over.</summary>
    internal void CloseMenu(bool recapture = true)
    {
        if (!Menu.IsOpen) return;
        Menu.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>Every playing frame: the menu closes once the rod left the hand, else shows the pack's bait and the
    /// hook's, and the hover.</summary>
    internal void Update(World w)
    {
        if (!Menu.IsOpen) return;
        if (!w.IsPlaying || RodBait.HeldRod(w.Inventory) is not { } rod)
        {
            CloseMenu();
            return;
        }
        Menu.Show(RodBaiting.BaitsIn(w.Inventory), RodBait.Of(rod));
        Menu.Hover = inputManager.Mouse is { } mouse ? renderManager.Ui.ToCanvas(mouse.Position) : null;
    }

    /// <summary>Whether a left-click at <paramref name="windowPos"/> would land on a bait card, TAKE OFF or CLOSE: what
    /// the button click sounds answer to.</summary>
    internal bool OverButton(Vector2 windowPos) =>
        Menu.IsOpen && BaitMenuLayout.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize,
            Menu.Baits.Count, out _) is BaitMenuHitKind.Bait or BaitMenuHitKind.TakeOff or BaitMenuHitKind.Close;

    /// <summary>Routes one left-click on the menu.</summary>
    internal void HandleClick(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w || !Menu.IsOpen) return;
        switch (BaitMenuLayout.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, Menu.Baits.Count,
                    out var card))
        {
            case BaitMenuHitKind.Bait:
                PickBait(w, Menu.Baits[card].Id);
                break;
            case BaitMenuHitKind.TakeOff:
                PickBait(w, 0);
                break;
            case BaitMenuHitKind.Close:
                CloseMenu();
                break;
        }
    }

    /// <summary>Puts <paramref name="baitId"/> on the hook (0 takes it off), the scenario seam: locally, and connected
    /// predicted here and sent for the server to judge. The menu closes on a change.</summary>
    internal bool PickBait(World w, ushort baitId)
    {
        if (!RodBaiting.Apply(w.Inventory, baitId)) return false;
        if (session.Client != null)
            w.Intents.RaiseIntent(WorldIntent.FishBait(w.Camera.AimEye, w.Camera.ViewDirection, baitId));
        w.Hud.Toast.Show(baitId == 0 ? "The hook is bare" : $"Baited with {Inventory.DisplayName(baitId)}");
        CloseMenu();
        return true;
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
