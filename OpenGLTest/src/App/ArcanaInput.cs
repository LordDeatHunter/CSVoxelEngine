using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Codex;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.SpellBuilder;

namespace VoxelEngine.App;

/// <summary>
/// The input of the two arcana screens, the spell builder (opened from a spell table with a staff in hand,
/// else a hint toast) and the codex (opened by the Codex Arcana): closing them (E, Escape, the pause menu, the
/// death screen, or the held staff or the codex going away), the cursor and look capture while one is open,
/// their presses, drags and releases, and the bind, clear and study requests, which are predicted locally and
/// sent as inventory intents. Only one of the two is ever open. Owned by Program; main thread only.
/// </summary>
internal sealed class ArcanaInput
{
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly SpellBuilderView view;
    private readonly CodexView codex;
    private readonly ClientSession session;

    // Whether the rune being dragged was picked up out of a socket (dropping it off the circle removes it)
    // rather than off a shelf (dropping it on the circle sockets it)
    private bool _dragFromSocket;

    // The staff the builder was opened for: a different tool in hand (dropped, swapped, or replaced by
    // a server snapshot) closes it, so a bind never lands on a staff the panel was not showing.
    private int _openedToolInstance;

    internal ArcanaInput(InputManager inputManager, RenderManager renderManager, SpellBuilderView view, CodexView codex,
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

    /// <summary>The wheel over a rune shelf of the open builder scrolls that shelf a row a notch.</summary>
    internal void HandleScroll(Vector2 windowPos, float wheelY)
    {
        if (!view.IsOpen || wheelY == 0f) return;
        if (SpellBuilderLayout.ShelfAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize) is { } shelf)
            view.ScrollShelf(shelf, -Math.Sign(wheelY));
    }

    /// <summary>
    /// Opens the builder, or closes whichever screen is open: the mouse is freed for clicking (and the look
    /// frozen) while one is open, then captured again. Opening rebuilds the known-part columns and shows the
    /// held staff's selected slot; closing drops the selection.
    /// </summary>
    internal void SetOpen(bool open)
    {
        // Only a playing world has a builder; while loading, SuppressLook belongs to the World
        if (Program.ActiveWorld is not { IsPlaying: true } w) return;
        codex.Reset();
        view.IsOpen = open;
        if (open)
        {
            view.Invalidate();
            view.Refresh(w.Inventory, w.Camera.IsCreative);
            if (HeldStaff.TryGet(w.Inventory, out var staff, out var stack))
            {
                var component = stack.Get<StaffComponent>();
                view.SelectSlot(component.Selected, staff, component);
                _openedToolInstance = w.Inventory.SelectedToolInstance;
            }
        }
        else
        {
            view.ClearSelection();
        }
        Capture(w, open);
    }

    /// <summary>Opens or closes the codex screen; opening closes the builder and lists what can be studied.</summary>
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

    /// <summary>A spell table claimed the right-click: opens the builder with a staff in hand, else shows the hint.</summary>
    internal void OpenFromStation(World w)
    {
        if (HeldStaff.TryGet(w.Inventory, out _, out _))
            SetOpen(true);
        else
            w.Toast.Show(SpellBuilderText.HoldStaffHint);
    }

    /// <summary>
    /// Every playing frame: closes an open builder whose staff left the hand and an open codex whose book left
    /// the inventory; otherwise refreshes the open screen (the builder's columns, a no-op unless creative or
    /// the known parts changed; the codex's study strip and its drag).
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
        view.Refresh(w.Inventory, w.Camera.IsCreative);
        if (renderManager.Ui.Pointer is { } over) view.Drag.Move(over);
    }

    /// <summary>
    /// A left press on the open screen: on the codex, a held item in the study strip is picked up; on the
    /// builder, a rune off a shelf, a held reagent, or whatever sits in the pressed socket.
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
        var on = view.HitAt(p, renderManager.Ui.ScreenSize, staff);
        if (view.PartAt(on) is not { } part) return;
        _dragFromSocket = on.Kind == SpellBuilderHitKind.Socket;
        view.Drag.Press(part, p);
    }

    /// <summary>A right press on the open builder: takes the rune or reagent under the pointer out of the active stage.</summary>
    internal void HandleRightPress(Vector2 windowPos)
    {
        if (!view.IsOpen) return;
        if (Program.ActiveWorld is not { IsPlaying: true } w || !HeldStaff.TryGet(w.Inventory, out var staff, out _)) return;
        var on = view.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, staff);
        if (view.PartAt(on) is { } part) view.Remove(part);
    }

    /// <summary>Scenario seam: sockets the part of <paramref name="key"/> into the open builder's active stage, as a drop on the circle does.</summary>
    internal bool SocketRune(string key)
    {
        if (!view.IsOpen || SpellPartRegistry.TryGetByKey(key) is not { } part) return false;
        view.Place(part);
        return true;
    }

    /// <summary>Scenario seam: shows stage <paramref name="stage"/> on the open builder's circle, as a click on its chip does.</summary>
    internal void SelectStage(int stage) => view.SelectStage(stage);

    /// <summary>Scenario seam: presses BIND; false when the bind is refused.</summary>
    internal bool Bind(World w) => RequestBind(w);


    /// <summary>
    /// A left release on the open screen. On the codex: an item picked up from the strip is studied when it was
    /// dropped anywhere on the book or clicked in place, and a click on an aspect shows it. On the builder: a
    /// rune or reagent clicked in place toggles in the active stage, one dragged off a shelf onto the circle is
    /// socketed, one dragged out of a socket off the circle is removed; a slot or a stage chip selects, BIND
    /// and CLEAR request their change.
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
        var hit = view.HitAt(renderManager.Ui.ToCanvas(windowPos), renderManager.Ui.ScreenSize, staff);
        if (view.Drag.Release(out var part, out var lifted))
        {
            var onCircle = hit.Kind is SpellBuilderHitKind.Circle or SpellBuilderHitKind.Socket;
            if (!lifted)
            {
                if (!_dragFromSocket) view.Toggle(part);
            }
            else if (_dragFromSocket)
            {
                if (!onCircle) view.Remove(part);
            }
            else if (onCircle)
            {
                view.Place(part);
            }
            return;
        }
        switch (hit.Kind)
        {
            case SpellBuilderHitKind.Stage:
                view.SelectStage(hit.Index);
                break;
            case SpellBuilderHitKind.Slot:
                view.SelectSlot(hit.Index, staff, stack.Get<StaffComponent>());
                break;
            case SpellBuilderHitKind.Bind:
                RequestBind(w);
                break;
            case SpellBuilderHitKind.Clear:
                RequestClear(w);
                break;
        }
    }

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

    // Predicted locally; while connected the intent goes out and the server's InventoryState keeps or
    // reverts it. In singleplayer the send returns false and the local change stands (the
    // GameplayInput.RequestCycleStaff pattern).
    private bool RequestBind(World w)
    {
        var keys = view.PartKeys();
        if (!HeldStaff.TryBind(w.Inventory, view.Slot, keys, w.Camera.IsCreative)) return false;
        session.SendInventoryIntent(InventoryIntent.BindStaffSlot(view.Slot, keys));
        return true;
    }

    private void RequestClear(World w)
    {
        if (HeldStaff.TryClear(w.Inventory, view.Slot))
            session.SendInventoryIntent(InventoryIntent.ClearStaffSlot(view.Slot));
    }
}
