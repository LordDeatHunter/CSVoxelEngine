using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Quests;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Platform;
using VoxelEngine.Quests;
using VoxelEngine.Rendering;
using VoxelEngine.UI.Quests;

namespace VoxelEngine.App;

/// <summary>
/// The [P] quest book's input. P toggles it from a clean play state (no chat, pause menu, death screen or other
/// panel). While it is up the cursor is free, the look frozen, and the mouse is the book's:
/// <list type="bullet">
/// <item>a left press that travels <see cref="QuestConfig.DragThreshold"/> pans, until the page's quests are just out of
/// sight;</item>
/// <item>a release that never traveled selects the quest under the pointer (a gateway opens the other page it stands on),
/// or clears the selection on empty space (a click inside the details panel keeps it);</item>
/// <item>a click on a row of the page list opens that page, as do the number keys, and Up and Down (or PageUp and
/// PageDown) step through them;</item>
/// <item>a click on the tracked quest, a parent a locked quest waits for or the quest-complete card goes to that quest on
/// its page, and P goes to it while its card is up;</item>
/// <item>the wheel zooms about the pointer;</item>
/// <item>the details panel's EQUIP button equips the selected quest (<see cref="QuestTracker"/>);</item>
/// <item>in creative, Shift+left-click on a quest earns it and every quest it depends on, and Shift+right-click
/// unearns it and every quest that depends on it (<see cref="QuestLog.ForceEarn"/>, <see cref="QuestLog.ForceUnearn"/>);
/// on a client the server applies it to the player's own log and sends the log back.</item>
/// </list>
/// P, E and Escape close it. The open page and every page's pan and zoom live in the local player's
/// <see cref="Saves.QuestViewData"/>, so they are where they were on the next open. Owned by <see cref="GameplayInput"/>;
/// main thread only.
/// </summary>
internal sealed class QuestBookInput
{
    private readonly InputManager inputManager;
    private readonly RenderManager renderManager;
    private readonly ClientSession session;
    private readonly GroupInput group;
    private bool pWasPressed;

    // The keys that change the page: 1-9 open that page, the rest step up or down the list
    private const int NumberedPages = 9;
    private static readonly Key[] PageKeys =
        [.. InventoryPanelInput.NumberKeys[..NumberedPages], Key.Up, Key.PageUp, Key.Down, Key.PageDown];
    private const int FirstStepDown = NumberedPages + 2;
    private readonly bool[] pageKeyWasPressed = new bool[PageKeys.Length];

    internal QuestBookInput(InputManager inputManager, RenderManager renderManager, ClientSession session, GroupInput group)
    {
        this.inputManager = inputManager;
        this.renderManager = renderManager;
        this.session = session;
        this.group = group;
    }

    /// <summary>The book's state, which the UI pass draws.</summary>
    internal QuestBookView View { get; } = new();

    internal bool IsOpen => View.IsOpen;

    internal void Open(World w)
    {
        if (!w.IsPlaying || View.IsOpen) return;
        View.Open(w.LocalPlayer.QuestView, w.LocalPlayer.Quests, renderManager.Ui.ScreenSize);
        Capture(w, true);
    }

    /// <summary>Closes the book; <paramref name="recapture"/> false leaves the cursor to whatever is taking over.</summary>
    internal void Close(bool recapture = true)
    {
        if (!View.IsOpen) return;
        View.Close();
        group.View.Close();
        if (recapture && Program.ActiveWorld is { } w) Capture(w, false);
    }

    /// <summary>The frame's polling: the P toggle and the page keys (when <paramref name="mayToggle"/>), and while open the
    /// pointer, the pan drag and the quests that just became new on the open page.</summary>
    internal void Update(World w, bool mayToggle)
    {
        var pPressed = inputManager.Keyboard?.IsKeyPressed(Key.P) == true;
        if (pPressed && !pWasPressed && mayToggle)
        {
            if (View.IsOpen) Close();
            else
            {
                Open(w);
                if (w.LocalPlayer.QuestToasts.Current is { } done) GoTo(done);
            }
        }
        pWasPressed = pPressed;
        PollPageKeys(w, mayToggle && View.IsOpen);

        if (!View.IsOpen) return;
        View.MarkSeen();
        var canvas = renderManager.Ui.ScreenSize;
        View.KeepInSight(canvas);
        if (inputManager.Mouse == null) return;
        var pointer = renderManager.Ui.ToCanvas(inputManager.Mouse.Position);
        View.Hover = pointer;
        if (inputManager.Mouse.IsButtonPressed(MouseButton.Left)) View.TrackPress(pointer, canvas);
        else View.EndPress();
    }

    // Follows every page key even while it does nothing, so one held through the open is not a press
    private void PollPageKeys(World w, bool mayTurn)
    {
        for (var i = 0; i < PageKeys.Length; i++)
        {
            var pressed = inputManager.Keyboard?.IsKeyPressed(PageKeys[i]) == true;
            if (pressed && !pageKeyWasPressed[i] && mayTurn)
            {
                var step = i < FirstStepDown ? -1 : 1;
                ShowPage(i < NumberedPages ? i : QuestPageList.Stepped(View.Page, step, PageCount(w)));
            }
            pageKeyWasPressed[i] = pressed;
        }
    }

    private static int PageCount(World w) => w.LocalPlayer.Quests.Book.Pages.Count;

    /// <summary>Opens page <paramref name="page"/>, as a click on its row does; an index past the last page is ignored.</summary>
    internal void ShowPage(int page) => View.ShowPage(page, renderManager.Ui.ScreenSize);

    /// <summary>Shows <paramref name="quest"/> on its page, centered, with its details: where every link to a quest leads.</summary>
    internal void GoTo(QuestType quest) => View.GoTo(quest, renderManager.Ui.ScreenSize);

    /// <summary>Clicks <paramref name="quest"/>'s node on the open page: a gateway opens the other page it stands on.</summary>
    internal void Click(QuestType quest) => View.Click(quest, renderManager.Ui.ScreenSize);

    /// <summary>Whether a left-click at <paramref name="windowPoint"/> would press a row of the page list or the tracked
    /// quest under it.</summary>
    internal bool OverButton(Vector2 windowPoint, World w)
    {
        var point = renderManager.Ui.ToCanvas(windowPoint);
        return QuestBookLayout.Pages(PageCount(w)).RowAt(point) != null || OverTracked(point, w);
    }

    private static bool OverTracked(Vector2 point, World w) =>
        QuestTracker.Current(w.LocalPlayer.Quests, w.LocalPlayer.QuestView) != null
        && QuestBookLayout.Tracked(PageCount(w)).Contains(point);

    /// <summary>A left press starts tracking: a click until it travels, then a pan. A press on the group controls or the
    /// page list never pans.</summary>
    internal void HandlePress(Vector2 windowPoint, World w)
    {
        var point = renderManager.Ui.ToCanvas(windowPoint);
        if (group.Claims(point, QuestBookLayout.GroupButton(PageCount(w))) || OverButton(windowPoint, w)) return;
        View.BeginPress(point);
    }

    /// <summary>A left release: a press that never panned clicks what is under the pointer, the topmost first.</summary>
    internal void HandleRelease(Vector2 windowPoint, World w)
    {
        var dragged = View.Dragging;
        View.EndPress();
        if (dragged) return;
        var canvas = renderManager.Ui.ScreenSize;
        var point = renderManager.Ui.ToCanvas(windowPoint);
        var log = w.LocalPlayer.Quests;
        if (w.LocalPlayer.QuestToasts.Current is { } done && QuestBookLayout.ToastCard(canvas, View.Selected != null).Contains(point))
        {
            GoTo(done);
            return;
        }
        if (group.Click(point, QuestBookLayout.GroupButton(PageCount(w)))) return;
        if (QuestBookLayout.Pages(PageCount(w)).RowAt(point) is { } page)
        {
            ShowPage(page);
            return;
        }
        if (OverTracked(point, w) && QuestTracker.Current(log, View.Data) is { } tracked)
        {
            GoTo(tracked);
            return;
        }
        if (View.Selected is { } selected && QuestBookLayout.Details(canvas).Contains(point))
        {
            ClickDetails(log, selected, canvas, point);
            return;
        }
        var clicked = QuestBookLayout.NodeAt(log, View.Page, View.Camera, canvas, point);
        if (clicked != null && CreativeShift(w))
        {
            View.Selected = clicked;
            Force(w, clicked, earn: true);
            return;
        }
        View.Click(clicked, canvas);
    }

    // The details panel: an unlocked quest's EQUIP button, a locked one's list of parents to finish
    private void ClickDetails(QuestLog log, QuestType selected, Vector2 canvas, Vector2 point)
    {
        if (!log.IsPreview(selected))
        {
            if (QuestBookLayout.EquipButton(canvas).Contains(point)) QuestTracker.Toggle(log, View.Data, selected);
            return;
        }
        var row = 0;
        foreach (var parent in QuestBookLayout.OpenParents(log, selected))
        {
            if (!QuestBookLayout.OpenParentRow(canvas, row++).Contains(point)) continue;
            if (log.IsVisible(parent)) GoTo(parent);
            return;
        }
    }

    /// <summary>A right release: in creative with Shift held, unearns the quest under the pointer and everything after it.</summary>
    internal void HandleRightRelease(Vector2 windowPoint, World w)
    {
        if (!CreativeShift(w) || group.IsOpen) return;
        var canvas = renderManager.Ui.ScreenSize;
        var point = renderManager.Ui.ToCanvas(windowPoint);
        if (View.Selected != null && QuestBookLayout.Details(canvas).Contains(point)) return;
        if (QuestBookLayout.NodeAt(w.LocalPlayer.Quests, View.Page, View.Camera, canvas, point) is { } quest)
            Force(w, quest, earn: false);
    }

    private bool CreativeShift(World w) =>
        w.Camera.IsCreative && inputManager.Keyboard is { } keyboard
                            && (keyboard.IsKeyPressed(Key.ShiftLeft) || keyboard.IsKeyPressed(Key.ShiftRight));

    // Singleplayer edits its own log; a client asks the server, which owns its progress and sends the log back
    private void Force(World w, QuestType quest, bool earn)
    {
        if (w.IsClientMode)
        {
            session.SendInventoryIntent(InventoryIntent.CreativeQuest(quest.Id, earn));
            return;
        }
        var log = w.LocalPlayer.Quests;
        if (earn) log.ForceEarn(quest);
        else log.ForceUnearn(quest);
    }

    /// <summary>The wheel zooms about the pointer; <paramref name="wheelY"/> above 0 (toward the top) zooms in.</summary>
    internal void HandleScroll(Vector2 windowPoint, float wheelY)
    {
        if (wheelY == 0f) return;
        View.ZoomAbout(renderManager.Ui.ToCanvas(windowPoint), renderManager.Ui.ScreenSize,
            MathF.Pow(QuestConfig.ZoomStep, wheelY));
    }

    /// <summary>Scenario seam: zooms by <paramref name="factor"/> about a canvas point (the canvas center when null).</summary>
    internal void ZoomAt(Vector2? canvasPoint, float factor)
    {
        var canvas = renderManager.Ui.ScreenSize;
        View.ZoomAbout(canvasPoint ?? canvas * 0.5f, canvas, factor);
    }

    /// <summary>Scenario seam: pans as a drag of <paramref name="travel"/> canvas units would.</summary>
    internal void PanBy(Vector2 travel) => View.PanBy(travel, renderManager.Ui.ScreenSize);

    private void Capture(World w, bool open)
    {
        w.Camera.SuppressLook = open;
        inputManager.Mouse?.Cursor.CursorMode = open ? CursorMode.Normal : CursorMode.Disabled;
    }
}
