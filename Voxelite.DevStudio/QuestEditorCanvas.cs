using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.Saves;
using VoxelEngine.UI.Quests;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The QUESTS tab's canvas: the open page drawn exactly as the in-game book draws it
/// (<see cref="QuestBookRenderer.DrawGraph"/>) between the side panels, with the page list over its left edge
/// (<see cref="QuestPagePanel"/>), one pan and zoom per page, and everything the mouse does on it: selecting, dragging nodes
/// and labels, the selection box, right-drag links, panning and zooming. What an action did comes back as a status line.
/// </summary>
internal sealed class QuestEditorCanvas(QuestEditorState state)
{
    private enum Drag { None, Pan, Node, Link, Marquee, Label }

    private const float Pad = DevStudioUi.Pad;
    private const double DoubleClickSeconds = 0.35;
    // How near a line a click has to land to select that link, in canvas units
    private const float LinkTolerance = 6f;
    // The most a page is zoomed in when it is framed
    private const float FrameMaxZoom = 1.4f;

    private readonly Dictionary<string, QuestPageView> _cameras = new(StringComparer.Ordinal);
    private Drag _drag;
    // The label being dragged
    private string? _dragLabel;
    // The quest being dragged or linked from
    private string? _dragQuest;
    // A middle-button pan, which never clears the selection the way an unmoved left click on empty canvas does
    private bool _panOnly;
    // The far corner of the selection box being shift-dragged from _pressAt
    private Vector2 _marqueeTo;
    private Vector2 _pressAt;
    private Vector2 _pressPan;
    private Vector2 _grabbed;
    // Where every selected quest sat when a node drag began, so the whole selection moves with the dragged one
    private readonly Dictionary<string, Vector2> _grabbedMany = new(StringComparer.Ordinal);
    // The last click on empty canvas, and the last on a node, for double-clicks
    private double _lastClickTime = double.NegativeInfinity;
    private Vector2 _lastClickAt;
    private double _lastNodeTime = double.NegativeInfinity;
    private string? _lastNode;
    // Numbers each drag, so a later drag of the same node is a step of its own
    private int _dragSerial;
    private Vector2 _screen = new(1600f, 900f);
    // The renderer of the last draw, for measuring labels
    private UIRenderer? _ui;

    private QuestEditorState State { get; } = state;

    private QuestPagePanel Pages { get; } = new(state, new Vector2(Left + Space.Md, Top + Space.Md));

    // The canvas strip between the two side panels, under the top bar
    public const float Left = Pad * 2f + DevStudioUi.PanelWidth;
    public const float Top = Pad + QuestEditorPage.TopBarH + Space.Sm;

    public float Right => _screen.X - Pad * 2f - DevStudioUi.PanelWidth;

    /// <summary>The open page's pan and zoom; a page opened for the first time is framed.</summary>
    private QuestPageView Camera
    {
        get
        {
            var page = State.OpenPageId ?? "";
            if (!_cameras.TryGetValue(page, out var camera)) _cameras[page] = camera = Framed();
            return camera;
        }
    }

    /// <summary>Whether the point is on the canvas itself, outside the panels around and over it.</summary>
    public bool Over(Vector2 point) => point.X > Left && point.X < Right && point.Y > Top && !Pages.Contains(point);

    /// <summary>The grid position under a canvas point.</summary>
    public Vector2 ToGrid(Vector2 point) => QuestBookLayout.ToGrid(point, Camera, _screen);

    /// <summary>The grid position in the middle of the canvas, where a button adds things.</summary>
    public Vector2 Middle => ToGrid(Room.Center);

    // The canvas right of the page list
    private UiRect Room => UiRect.FromTopLeft(new Vector2(Pages.Right, Top), new Vector2(Right - Pages.Right, _screen.Y - Top - Pad * 6f));

    /// <summary>Frames the open page, or opens the page of the quest with <paramref name="id"/> and centers on it, close
    /// enough to read.</summary>
    public void Frame(Vector2 screen, string? id)
    {
        _screen = screen;
        if (id != null)
        {
            State.Select(id);
            Camera.Zoom = MathF.Max(Camera.Zoom, 1f);
            CenterOnSelection();
            return;
        }
        _cameras[State.OpenPageId ?? ""] = Framed();
    }

    private QuestPageView Framed()
    {
        var page = State.OpenPageIndex;
        var points = State.Preview.Quests.Select(q => q.PlaceOn(page)).OfType<Vector2>()
            .Concat(State.Preview.Labels.Where(l => l.Page == page).Select(l => l.Position)).ToList();
        return QuestBookLayout.Framed(points, Room, _screen, FrameMaxZoom);
    }

    private void CenterOnSelection()
    {
        var places = State.SelectedQuestIds
            .Select(id => State.Preview.TryGet(id, out var quest) ? quest.PlaceOn(State.OpenPageIndex) : null)
            .Concat(State.Preview.Labels.Where(l => l.Id == State.SelectedLabel).Select(l => (Vector2?)l.Position))
            .OfType<Vector2>().ToList();
        if (places.Count == 0) return;
        var middle = (places.Aggregate(Vector2.Min) + places.Aggregate(Vector2.Max)) * 0.5f;
        QuestBookLayout.CenterOn(Camera, middle, Room.Center, _screen);
    }

    // Where the quest's node is drawn, or null when it does not stand on the open page
    private Vector2? NodeCenter(string id) =>
        State.Preview.TryGet(id, out var quest) && quest.PlaceOn(State.OpenPageIndex) is { } place
            ? QuestBookLayout.ToCanvas(place, Camera, _screen)
            : null;

    // ---- drawing

    /// <summary>Draws the open page over the whole window, then the page list; the studio's panels go over it.</summary>
    public void Draw(UIRenderer ui, Vector2? pointer, float time)
    {
        _screen = ui.ScreenSize;
        _ui = ui;
        var page = State.OpenPageIndex;
        var camera = Camera;
        var book = State.Preview;
        var hovered = pointer is { } p && _drag is Drag.None or Drag.Link && Over(p)
            ? QuestBookLayout.NodeAt(book.Quests, page, _ => true, camera, _screen, p)
            : null;
        ui.Quests.DrawGraph(book, page, camera, _ => true, _ => false, q => State.IsSelected(q.Id), hovered, time);

        if (_drag == Drag.Marquee)
        {
            var box = MarqueeBox();
            ui.DrawRect(box.Center, box.Size, AccentAmber.WithAlpha((byte)40));
            ui.DrawBorder(box.Center, box.Size, 1.5f, AccentAmber);
        }

        // The link being right-dragged: a gold line from its parent to the pointer
        if (_drag == Drag.Link && _dragQuest != null && NodeCenter(_dragQuest) is { } from && pointer is { } tip)
            ui.Quests.DrawLine(from, tip, QuestConfig.EdgeThickness * camera.Zoom, AccentAmber);

        // A gold corner mark on every quest with unsaved edits
        foreach (var quest in book.Quests)
        {
            if (!State.IsQuestDirty(quest.Id) || quest.PlaceOn(page) is not { } place) continue;
            var node = QuestBookLayout.NodeSize(camera, quest);
            ui.DrawRect(QuestBookLayout.ToCanvas(place, camera, _screen) - new Vector2(node * 0.36f), new Vector2(node * 0.16f), AccentAmber);
        }

        // The selected link, drawn again in gold over the graph, between the node rims so it never covers an icon
        if (State.SelectedLink is { } link && book.TryGet(link.Child, out var child) && book.TryGet(link.Parent, out var parent)
            && NodeCenter(link.Parent) is { } start && NodeCenter(link.Child) is { } end)
        {
            var startRim = QuestBookLayout.NodeSize(camera, parent) * 0.5f;
            var endRim = QuestBookLayout.NodeSize(camera, child) * 0.5f;
            var along = end - start;
            if (along.Length() > startRim + endRim)
            {
                along = Vector2.Normalize(along);
                ui.Quests.DrawLine(start + along * startRim, end - along * endRim, QuestConfig.EdgeThickness * camera.Zoom * 1.5f,
                    AccentAmber);
            }
        }

        // The selected label, outlined in gold
        if (State.SelectedLabel is { } name && book.Labels.FirstOrDefault(l => l.Id == name && l.Page == page) is { } selectedLabel)
        {
            var bounds = ui.Quests.LabelBounds(selectedLabel, camera, _screen);
            ui.DrawBorder(bounds.Center, bounds.Size, 1.5f, AccentAmber);
        }

        if (State.ErrorQuestId is { } bad && book.TryGet(bad, out var broken) && NodeCenter(bad) is { } at)
            ui.DrawBorder(at, new Vector2(QuestBookLayout.NodeSize(camera, broken) * 1.3f), 3f, DangerRed);

        Pages.Draw(ui, time);
    }

    // ---- input

    /// <summary>A left press on the page list or the canvas. True when it was on either; <paramref name="said"/> is the
    /// status line of what it did, or null.</summary>
    public bool MouseDown(Vector2 point, double time, bool ctrl, bool shift, out string? said)
    {
        if (Pages.Click(point, out said, out var moved))
        {
            // Moved quests came along to their new page: show where they landed
            if (moved) CenterOnSelection();
            return true;
        }
        if (!Over(point)) return false;

        _pressAt = point;
        var node = QuestBookLayout.NodeAt(State.Preview.Quests, State.OpenPageIndex, _ => true, Camera, _screen, point);
        if (node == null && shift)
        {
            // A shift-double-click adds a label; a shift-press starts the selection box
            if (time - _lastClickTime < DoubleClickSeconds && Vector2.Distance(point, _lastClickAt) < 8f)
            {
                _lastClickTime = double.NegativeInfinity;
                said = $"Added {State.AddLabel(ToGrid(point))}";
                return true;
            }
            _lastClickTime = time;
            _lastClickAt = point;
            _drag = Drag.Marquee;
            _marqueeTo = point;
            State.Select(null);
            return true;
        }
        if (node == null && LabelAt(point) is { } label)
        {
            State.SelectLabel(label.Id);
            State.Gesture = $"drag {++_dragSerial}";
            _drag = Drag.Label;
            _dragLabel = label.Id;
            _grabbed = label.Position;
            return true;
        }
        if (node == null
            && QuestBookLayout.LinkAt(State.Preview.Quests, State.OpenPageIndex, _ => true, Camera, _screen, point, LinkTolerance) is { } hit)
        {
            State.SelectLink(hit.Child.Id, hit.Parent.Id);
            return true;
        }
        if (node == null)
        {
            var doubleClick = time - _lastClickTime < DoubleClickSeconds && Vector2.Distance(point, _lastClickAt) < 8f;
            _lastClickTime = time;
            _lastClickAt = point;
            if (doubleClick)
            {
                State.AddQuest(ToGrid(point), State.SelectedQuest?.Icon);
                said = $"Added {State.SelectedQuestId}";
                return true;
            }
            StartPan(point, panOnly: false);
            return true;
        }

        if (ctrl)
        {
            State.ToggleSelected(node.Id);
            return true;
        }

        // A second click on a gateway follows it to the next of its pages
        var again = !shift && _lastNode == node.Id && time - _lastNodeTime < DoubleClickSeconds;
        _lastNode = node.Id;
        _lastNodeTime = time;
        if (again && node.IsGateway)
        {
            _lastNode = null;
            State.OpenPage(State.Preview.Pages[node.LeadsTo(State.OpenPageIndex)].Id);
            State.Select(node.Id);
            CenterOnSelection();
            return true;
        }

        // A press on a quest of a multi-selection keeps the selection, so dragging it moves them all
        if (shift || !State.IsSelected(node.Id)) State.Select(node.Id);
        State.Gesture = $"drag {++_dragSerial}";
        _drag = Drag.Node;
        _dragQuest = node.Id;
        _grabbed = node.PlaceOn(State.OpenPageIndex)!.Value;
        _grabbedMany.Clear();
        // A shift-drag takes every quest linked to this one; a plain drag takes the selection
        foreach (var id in shift ? State.ComponentOf(node.Id) : State.SelectedQuestIds)
            if (State.Preview.TryGet(id, out var quest) && quest.PlaceOn(State.OpenPageIndex) is { } place)
                _grabbedMany[id] = place;
        return true;
    }

    /// <summary>A right press on a node starts a link from it; <see cref="RightUp"/> ends it.</summary>
    public void RightDown(Vector2 point)
    {
        if (!Over(point)) return;
        if (QuestBookLayout.NodeAt(State.Preview.Quests, State.OpenPageIndex, _ => true, Camera, _screen, point) is not { } node) return;
        _pressAt = point;
        _drag = Drag.Link;
        _dragQuest = node.Id;
    }

    /// <summary>Ends a right-drag link: on another node it makes that node depend on the start, on empty canvas it adds a
    /// quest there depending on the start, anywhere else (or with no travel) it does nothing. Returns the status line, or
    /// null.</summary>
    public string? RightUp(Vector2 point)
    {
        var parent = _drag == Drag.Link ? _dragQuest : null;
        _drag = Drag.None;
        _dragQuest = null;
        if (parent == null || !Over(point) || Vector2.Distance(point, _pressAt) < QuestConfig.DragThreshold) return null;

        if (QuestBookLayout.NodeAt(State.Preview.Quests, State.OpenPageIndex, _ => true, Camera, _screen, point) is { } target)
            return State.AddParent(target.Id, parent) ?? $"{target.Id} now depends on {parent}";
        var icon = State.Find(parent)?.Quest.Icon;
        var added = State.AddQuest(ToGrid(point), icon, parent: parent);
        return $"Added {added}, which depends on {parent}";
    }

    // The topmost label whose text is under the point (labels draw in order, so the last drawn wins)
    private QuestLabel? LabelAt(Vector2 point)
    {
        if (_ui == null) return null;
        for (var i = State.Preview.Labels.Count - 1; i >= 0; i--)
        {
            var label = State.Preview.Labels[i];
            if (label.Page == State.OpenPageIndex && _ui.Quests.LabelBounds(label, Camera, _screen).Contains(point)) return label;
        }
        return null;
    }

    // The selection box: the rectangle between the shift-press and the pointer, whichever way it was dragged
    private UiRect MarqueeBox()
    {
        var min = Vector2.Min(_pressAt, _marqueeTo);
        return UiRect.FromTopLeft(min, Vector2.Max(_pressAt, _marqueeTo) - min);
    }

    /// <summary>A middle press: pans from anywhere over the canvas, nodes included.</summary>
    public void PanDown(Vector2 point)
    {
        if (Over(point)) StartPan(point, panOnly: true);
    }

    private void StartPan(Vector2 point, bool panOnly)
    {
        _pressAt = point;
        _drag = Drag.Pan;
        _panOnly = panOnly;
        _pressPan = new Vector2(Camera.PanX, Camera.PanY);
    }

    /// <summary>Follows a held press: pans, draws the selection box, or moves the grabbed quests once past the drag
    /// threshold.</summary>
    public void MouseMove(Vector2 point, bool alt)
    {
        var travel = point - _pressAt;
        switch (_drag)
        {
            case Drag.Marquee:
                _marqueeTo = point;
                var box = MarqueeBox();
                State.SelectMany(State.Preview.Quests
                    .Where(q => NodeCenter(q.Id) is { } center && box.Contains(center))
                    .Select(q => q.Id));
                break;
            case Drag.Pan:
                var pan = QuestBookLayout.PannedBy(_pressPan, travel, Camera.Zoom);
                Camera.PanX = pan.X;
                Camera.PanY = pan.Y;
                break;
            case Drag.Label when travel.Length() >= QuestConfig.DragThreshold && _dragLabel != null:
                State.MoveLabel(_dragLabel, _grabbed + GridTravel(travel), !alt);
                break;
            case Drag.Node when travel.Length() >= QuestConfig.DragThreshold && _dragQuest != null:
                State.MoveQuests(_dragQuest, _grabbed + GridTravel(travel), _grabbedMany, !alt);
                break;
        }
    }

    /// <summary>Ends a press. A press on empty canvas that never traveled far enough to pan clears the selection.</summary>
    public void MouseUp(Vector2 point)
    {
        var clicked = Vector2.Distance(point, _pressAt) < QuestConfig.DragThreshold;
        if (_drag == Drag.Pan && !_panOnly && clicked)
            State.Select(null);
        // A click (no drag) on one quest of a multi-selection narrows the selection to it
        if (_drag == Drag.Node && clicked && _dragQuest != null && State.SelectedQuestIds.Count > 1)
            State.Select(_dragQuest);
        _drag = Drag.None;
        _dragQuest = null;
        _dragLabel = null;
    }

    /// <summary>The wheel over the canvas zooms about the pointer.</summary>
    public void Scroll(Vector2 point, float wheel)
    {
        if (Over(point))
            QuestBookLayout.ZoomAbout(Camera, point, _screen, wheel > 0 ? QuestConfig.ZoomStep : 1f / QuestConfig.ZoomStep);
    }

    private Vector2 GridTravel(Vector2 travel) => travel / (QuestConfig.GridSpacing * Camera.Zoom);
}
