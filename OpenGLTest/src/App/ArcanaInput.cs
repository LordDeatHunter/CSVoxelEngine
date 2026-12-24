using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Audio;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Circle;
using VoxelEngine.UI.Codex;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.App;

/// <summary>
/// The input of the two arcana screens, the circle screen (opened from a spell table with a staff in hand, else a
/// hint toast) and the codex (opened by the Codex Arcana): closing them (E, Escape, the pause menu, the death screen,
/// or the held staff or the codex going away), the cursor and look capture while one is open, their presses, drags,
/// releases and keys, and the bind, clear and study requests, which are predicted locally and sent as inventory
/// intents. Only one of the two is ever open. Owned by Program; main thread only.
/// </summary>
internal sealed class ArcanaInput
{
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly CircleScreenView view;
    private readonly CodexView codex;
    private readonly ClientSession session;

    // The staff the circle screen was opened for: a different tool in hand (dropped, swapped, or replaced by
    // a server snapshot) closes it, so a bind never lands on a staff the screen was not showing.
    private int _openedToolInstance;

    internal ArcanaInput(InputManager inputManager, RenderManager renderManager, CircleScreenView view, CodexView codex,
        ClientSession session)
    {
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.view = view;
        this.codex = codex;
        this.session = session;
    }

    /// <summary>Whether either screen is up (it owns the mouse while it is).</summary>
    internal bool IsOpen => view.IsOpen || codex.IsOpen;

    /// <summary>
    /// Opens the circle screen, or closes whichever screen is open: the mouse is freed for clicking (and the look
    /// frozen) while one is open, then captured again. Opening shows the held staff's selected slot.
    /// </summary>
    internal void SetOpen(bool open)
    {
        // Only a playing world has the screen; while loading, SuppressLook belongs to the World
        if (Program.ActiveWorld is not { IsPlaying: true } w) return;
        codex.Reset();
        if (open && HeldStaff.TryGet(w.Inventory, out _, out var stack))
        {
            view.Creative = w.Camera.IsCreative;
            view.SelectSlot(stack.Get<StaffComponent>().Selected, stack.Get<StaffCirclesComponent>());
            _openedToolInstance = w.Inventory.SelectedToolInstance;
        }
        if (view.IsOpen != open) Program.PlayUi(open ? SfxLibrary.UiOpenGroup : SfxLibrary.UiCloseGroup);
        view.IsOpen = open;
        view.Drag.Cancel();
        Capture(w, open);
    }

    /// <summary>Opens or closes the codex screen; opening closes the circle screen and lists what can be studied.</summary>
    internal void SetCodexOpen(bool open)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w) return;
        if (!open)
        {
            SetOpen(false);
            return;
        }
        if (view.IsOpen) SetOpen(false);
        codex.IsOpen = true;
        codex.Refresh(w.Inventory, w.Camera.IsCreative);
        Capture(w, true);
    }

    /// <summary>A spell table claimed the right-click: opens the circle screen with a staff in hand, else shows the hint.</summary>
    internal void OpenFromStation(World w)
    {
        if (HeldStaff.TryGet(w.Inventory, out _, out _))
            SetOpen(true);
        else
            w.Toast.Show(CircleScreenView.HoldStaffHint);
    }

    /// <summary>
    /// Every playing frame: closes an open circle screen whose staff left the hand and an open codex whose book left
    /// the inventory; otherwise keeps the open screen's drag under the pointer (and the codex's study strip fresh).
    /// </summary>
    internal void Update(World w)
    {
        if (codex.IsOpen)
        {
            if (!CodexStudy.HasCodex(w.Inventory))
            {
                SetOpen(false);
                return;
            }
            codex.Refresh(w.Inventory, w.Camera.IsCreative);
            if (renderManager.Ui.Pointer is { } pointer) codex.Drag.Move(pointer);
            return;
        }
        if (!view.IsOpen) return;
        if (!HeldStaff.TryGet(w.Inventory, out _, out _) || w.Inventory.SelectedToolInstance != _openedToolInstance)
        {
            SetOpen(false);
            return;
        }
        view.Creative = w.Camera.IsCreative;
        if (renderManager.Ui.Pointer is { } over) view.Drag.Move(over);
    }

    /// <summary>
    /// A left press on the open screen: on the codex, a held item in the study strip is picked up; on the circle
    /// screen, an orb off the pack (of an aspect the player has learned) or the orb in the pressed place.
    /// </summary>
    internal void HandlePress(Vector2 windowPos)
    {
        var p = renderManager.Ui.ToCanvas(windowPos);
        if (codex.IsOpen)
        {
            var hit = CodexLayout.HitAt(p, renderManager.Ui.ScreenSize, AspectRegistry.All.Count, codex.Rows.Count);
            if (hit.Kind == CodexHitKind.Item) codex.Drag.Press(codex.Rows[hit.Index].Id, p);
            return;
        }
        if (Program.ActiveWorld is not { IsPlaying: true } w || !HeldStaff.TryGet(w.Inventory, out var staff, out _)) return;
        var on = HitAt(p, staff);
        if (on.Kind == CircleScreenHitKind.Orb)
        {
            var aspect = view.Pack[on.Index];
            if (view.Creative || w.Inventory.Arcana.Knows(aspect, 1))
                view.Drag.Press(new CircleDragItem(new ArcanaOrb(aspect), CirclePlaces.Pack), p);
            else
                view.Say(BookAspectNotes.Stage(w.Inventory.Arcana, aspect) == UI.Book.AspectStage.Unknown
                    ? "You have not met this aspect yet."
                    : "You have not learned " + aspect.Name + " yet.");
            return;
        }
        if (on.Place is { } place && view.At(place) is { } orb)
            view.Drag.Press(new CircleDragItem(orb, place), p);
    }

    /// <summary>A right press on the open circle screen: takes the orb under the pointer back off the circle.</summary>
    internal void HandleRightPress(Vector2 windowPos)
    {
        if (!view.IsOpen) return;
        if (Program.ActiveWorld is not { IsPlaying: true } w || !HeldStaff.TryGet(w.Inventory, out var staff, out _)) return;
        if (HitAt(renderManager.Ui.ToCanvas(windowPos), staff).Place is { } place && view.At(place) != null)
        {
            view.Take(place);
            Program.PlayUi(SfxLibrary.UiClickGroup);
        }
    }

    /// <summary>A key on the open circle screen: 1 to 4 show that slot of the staff, Enter binds, Delete clears.</summary>
    internal void HandleKey(Key key)
    {
        if (!view.IsOpen) return;
        if (Program.ActiveWorld is not { IsPlaying: true } w || !HeldStaff.TryGet(w.Inventory, out var staff, out var stack)) return;
        switch (key)
        {
            case >= Key.Number1 and <= Key.Number4 when key - Key.Number1 < staff.Slots:
                view.SelectSlot(key - Key.Number1, stack.Get<StaffCirclesComponent>());
                Program.PlayUi(SfxLibrary.UiClickGroup);
                break;
            case Key.Enter or Key.KeypadEnter:
                RequestBind(w);
                break;
            case Key.Delete or Key.Backspace:
                RequestClear(w);
                break;
        }
    }

    /// <summary>Scenario seam: shows <paramref name="slot"/> of the held staff on the open circle screen.</summary>
    internal bool SelectSlot(World w, int slot)
    {
        if (!view.IsOpen || !HeldStaff.TryGet(w.Inventory, out var staff, out var stack) || slot < 0 || slot >= staff.Slots)
            return false;
        view.SelectSlot(slot, stack.Get<StaffCirclesComponent>());
        return true;
    }

    /// <summary>Scenario seam: lays an orb of <paramref name="aspect"/> into <paramref name="place"/>
    /// (<see cref="CirclePlaces"/>), or into the first free place when null, as a drop or a click does.</summary>
    internal bool PlaceOrb(World w, string aspect, int? place)
    {
        if (!view.IsOpen || ArcanaRegistry.Catalog.TryGet(aspect) is not { } found) return false;
        if (!HeldStaff.TryGet(w.Inventory, out var staff, out _)) return false;
        var orb = new ArcanaOrb(found);
        return place is { } at
            ? view.Put(orb, at, staff.Arcana, w.Inventory.Arcana, view.Creative)
            : view.PutFirstFree(orb, staff.Arcana, w.Inventory.Arcana, view.Creative);
    }

    /// <summary>Scenario seam: presses BIND; false when the bind is refused (a press that only asks is not).</summary>
    internal bool Bind(World w) => RequestBind(w) != CircleBindStep.Refused;

    /// <summary>
    /// A left release on the open screen. On the codex: an item picked up from the strip is studied when it was
    /// dropped anywhere on the book or clicked in place, and a click on an aspect shows it. On the circle screen: an
    /// orb clicked in the pack goes into the first free place, one dragged onto a place goes there; an orb clicked on
    /// the circle is taken back, one dragged to another place moves (the two swap), one dragged off the circle is
    /// taken back; a slot is shown, and BIND, CLEAR and CLOSE do what they say.
    /// </summary>
    internal void HandleRelease(Vector2 windowPos)
    {
        if (Program.ActiveWorld is not { IsPlaying: true } w) return;
        if (codex.IsOpen)
        {
            ReleaseOnCodex(w, renderManager.Ui.ToCanvas(windowPos));
            return;
        }
        if (!HeldStaff.TryGet(w.Inventory, out var staff, out var stack)) return;
        var hit = HitAt(renderManager.Ui.ToCanvas(windowPos), staff);
        if (view.Drag.Release(out var item, out var lifted))
        {
            DropOrb(w, staff, item, lifted, hit.Place);
            return;
        }
        switch (hit.Kind)
        {
            case CircleScreenHitKind.Slot:
                view.SelectSlot(hit.Index, stack.Get<StaffCirclesComponent>());
                Program.PlayUi(SfxLibrary.UiClickGroup);
                break;
            case CircleScreenHitKind.Bind:
                RequestBind(w);
                break;
            case CircleScreenHitKind.Clear:
                RequestClear(w);
                break;
            case CircleScreenHitKind.Close:
                SetOpen(false);
                break;
        }
    }

    // Where a held orb ends up when the button comes up over `target` (a circle place, or null off the circle)
    private void DropOrb(World w, StaffItem staff, CircleDragItem item, bool lifted, int? target)
    {
        var study = w.Inventory.Arcana;
        bool changed;
        if (item.From == CirclePlaces.Pack)
        {
            changed = lifted
                ? target is { } onto && view.Put(item.Orb, onto, staff.Arcana, study, view.Creative)
                : view.PutFirstFree(item.Orb, staff.Arcana, study, view.Creative);
        }
        else if (lifted && target is { } moveTo)
        {
            changed = view.Move(item.From, moveTo, staff.Arcana);
        }
        else
        {
            view.Take(item.From);
            changed = true;
        }
        if (changed) Program.PlayUi(SfxLibrary.UiClickGroup);
    }

    private CircleScreenHit HitAt(Vector2 canvasPoint, StaffItem staff) => CircleScreenLayout.HitAt(canvasPoint,
        renderManager.Ui.ScreenSize, view.Pack.Count, ArcanaRegistry.Catalog.Base.Count, staff.Slots);

    /// <summary>
    /// Studies <paramref name="item"/> in the local player's codex and says what came of it. Predicted locally;
    /// while connected the intent goes out and the server's InventoryState keeps or reverts it. False when the
    /// study is refused (a toast says why when only the count is short).
    /// </summary>
    internal bool RequestStudy(World w, ushort item)
    {
        var known = w.Inventory.KnownPartCount;
        if (CodexStudy.Judge(w.Inventory, item, w.Camera.IsCreative) == CodexVerdict.NotEnough)
            w.Toast.Show(CodexText.NeedMore(new CodexRow(item, w.Inventory.CountFor(item), CodexStudy.CountNeeded(item))));
        if (!w.ItemUse.StudyItem(item)) return false;
        session.SendInventoryIntent(InventoryIntent.StudyItem(item));
        w.Toast.Show(CodexText.Studied(item, w.Inventory.KnownPartCount - known));
        ShowAspectOf(item);
        // At once, not on the next input update: a scenario studies without one
        codex.Refresh(w.Inventory, w.Camera.IsCreative);
        return true;
    }

    // Turns the right page to the first aspect the studied item carries, so the study is seen to land
    private void ShowAspectOf(ushort item)
    {
        var carried = AspectRegistry.ForItem(item);
        if (carried.Count == 0) return;
        var all = AspectRegistry.All;
        for (var i = 0; i < all.Count; i++)
        {
            if (!ReferenceEquals(all[i], carried[0])) continue;
            codex.SelectAspect(i);
            return;
        }
    }

    private void ReleaseOnCodex(World w, Vector2 p)
    {
        var hit = CodexLayout.HitAt(p, renderManager.Ui.ScreenSize, AspectRegistry.All.Count, codex.Rows.Count);
        if (!codex.Drag.Release(out var item, out var lifted))
        {
            if (hit.Kind == CodexHitKind.Aspect) codex.SelectAspect(hit.Index);
            return;
        }
        // A click studies the tile it was pressed on; a drag studies wherever on the book it is let go
        var inPlace = hit.Kind == CodexHitKind.Item && codex.Rows[hit.Index].Id == item;
        if (lifted ? hit.Kind != CodexHitKind.None : inPlace)
            RequestStudy(w, item);
    }

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }

    // Predicted locally (HeldCircles is the server's rule too); while connected the intent goes out and the server's
    // InventoryState keeps or reverts it. In singleplayer the send returns false and the local change stands.
    private CircleBindStep RequestBind(World w)
    {
        if (!HeldStaff.TryGet(w.Inventory, out _, out var stack)) return CircleBindStep.Refused;
        var bound = stack.Get<StaffCirclesComponent>().CircleAt(view.Slot);
        if (view.Circle.Equals(bound))
        {
            view.Say("This circle is already bound here.");
            return CircleBindStep.Refused;
        }
        var creative = w.Camera.IsCreative;
        var used = bound != null || stack.Get<StaffComponent>().IsBound(view.Slot);
        var step = view.PressBind(HeldCircles.Judge(w.Inventory, view.Slot, view.Circle, creative), used);
        if (step != CircleBindStep.Bind) return step;
        if (HeldCircles.TryBind(w.Inventory, view.Slot, view.Circle, creative) != CircleVerdict.Ok)
            return CircleBindStep.Refused;
        // Singleplayer counts the bind here; a client's is counted by the server
        w.LocalPlayer.LocalContext().Quests?.OnCircleBound();
        session.SendInventoryIntent(InventoryIntent.BindCircle(view.Slot, view.Circle.ToText()));
        view.Say(creative ? "Bound." : "Bound. The orbs are spent; the empty ones are back in your pack.");
        return step;
    }

    private void RequestClear(World w)
    {
        if (!HeldStaff.TryClear(w.Inventory, view.Slot))
        {
            // Nothing bound: only the table is swept
            if (HeldStaff.TryGet(w.Inventory, out _, out var held))
                view.SelectSlot(view.Slot, held.Get<StaffCirclesComponent>());
            return;
        }
        session.SendInventoryIntent(InventoryIntent.ClearStaffSlot(view.Slot));
        if (HeldStaff.TryGet(w.Inventory, out _, out var stack))
            view.SelectSlot(view.Slot, stack.Get<StaffCirclesComponent>());
        view.Say("The slot is cleared.");
    }
}
