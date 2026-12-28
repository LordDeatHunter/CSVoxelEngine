using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Quests;
using VoxelEngine.Saves;
using VoxelEngine.UI.Groups;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Quests;

/// <summary>
/// The [P] quest book's screen state: whether it is open, its open/close fade, the open page, the quest whose details show,
/// the pointer, and the press being tracked (a click until it travels <see cref="QuestConfig.DragThreshold"/>,
/// then a pan). The open page and each page's pan and zoom are the world's (<see cref="Data"/>, the local player's
/// <see cref="QuestViewData"/>), so they survive closing and, in singleplayer, saving. GL-free; main thread only.
/// </summary>
internal sealed class QuestBookView
{
    public bool IsOpen { get; private set; }

    /// <summary>The group card the book's GROUP button opens, shared with the map screen.</summary>
    public GroupView? Group { get; set; }

    public PanelTransition Transition { get; } = new();

    /// <summary>What the book remembers, bound on open to the world's.</summary>
    public QuestViewData Data { get; private set; } = new();

    /// <summary>The index of the open page.</summary>
    public int Page { get; private set; }

    /// <summary>The open page's pan and zoom, one of <see cref="Data"/>'s.</summary>
    public QuestPageView Camera { get; private set; } = new();

    /// <summary>The quest whose details panel shows, or null; always one that stands on the open page.</summary>
    public QuestType? Selected { get; set; }

    /// <summary>The pointer in canvas units, or null when it is off the window.</summary>
    public Vector2? Hover { get; set; }

    /// <summary>Where the current press went down, in canvas units, and the pan at that moment; null with no press.</summary>
    public Vector2? PressAt { get; private set; }

    private Vector2 _pressPan;
    private QuestLog? _log;
    // The quests that were new when they came up on the open page: they keep their dot until the page is left
    private readonly HashSet<int> _fresh = [];

    /// <summary>Whether the current press has traveled far enough to be a pan rather than a click.</summary>
    public bool Dragging { get; private set; }

    /// <summary>Opens the book on the page <paramref name="data"/> remembers.</summary>
    public void Open(QuestViewData data, QuestLog log, Vector2 canvas)
    {
        Data = data;
        _log = log;
        IsOpen = true;
        ShowPage(log.Book.PageIndex(data.Page) ?? 0, canvas);
    }

    public void Close()
    {
        IsOpen = false;
        EndPress();
    }

    /// <summary>Closes the book at once with nothing selected: the next world binds its own view on open.</summary>
    public void ResetForNewWorld()
    {
        Close();
        Selected = null;
        Data = new QuestViewData();
        Camera = new QuestPageView();
        Page = 0;
        _log = null;
        _fresh.Clear();
        Transition.Reset();
    }

    /// <summary>Opens page <paramref name="page"/> where it was last looking, framing its shown quests and its labels the
    /// first time. A selected quest that does not stand on it is let go.</summary>
    public void ShowPage(int page, Vector2 canvas)
    {
        EndPress();
        if (_log is not { } log || page < 0 || page >= log.Book.Pages.Count) return;
        var id = log.Book.Pages[page].Id;
        Page = page;
        Data.Page = id;
        var views = Data.Pages ??= [];
        if (!views.TryGetValue(id, out var camera)) views[id] = camera = Framed(log, page, canvas);
        Camera = camera;
        KeepInSight(canvas);
        if (Selected?.PlaceOn(page) == null) Selected = null;
        _fresh.Clear();
        MarkSeen();
    }

    /// <summary>Holds the open page's view where its quests are at most just out of sight (<see cref="QuestBookLayout.KeepInSight"/>).
    /// Every move here does it; the book's frame does it too, for a resized window and for quests that appear.</summary>
    public void KeepInSight(Vector2 canvas)
    {
        if (_log is { } log) QuestBookLayout.KeepInSight(Camera, QuestBookLayout.PageBox(log, Page), canvas);
    }

    private static QuestPageView Framed(QuestLog log, int page, Vector2 canvas)
    {
        var book = log.Book;
        var points = book.Quests.Where(log.IsVisible).Select(q => q.PlaceOn(page)).OfType<Vector2>()
            .Concat(book.Labels.Where(l => l.Page == page).Select(l => l.Position)).ToList();
        return QuestBookLayout.Framed(points, QuestBookLayout.GraphRoom(canvas, book.Pages.Count), canvas, QuestConfig.FrameMaxZoom);
    }

    /// <summary>Opens <paramref name="quest"/> with its details showing and its node centered, on page
    /// <paramref name="page"/>, by default the open page when it stands there, else its own.</summary>
    public void GoTo(QuestType quest, Vector2 canvas, int? page = null)
    {
        if (_log is not { } log) return;
        var target = page ?? (quest.PlaceOn(Page) != null ? Page : quest.Page);
        if (quest.PlaceOn(target) is not { } place) return;
        if (target != Page) ShowPage(target, canvas);
        EndPress();
        QuestBookLayout.CenterOn(Camera, place, QuestBookLayout.Focus(canvas, log.Book.Pages.Count), canvas);
        KeepInSight(canvas);
        Selected = quest;
    }

    /// <summary>A click on <paramref name="quest"/>'s node: a gateway opens the page it leads to, centered on it, any other
    /// quest shows its details; null (empty space) clears the selection.</summary>
    public void Click(QuestType? quest, Vector2 canvas)
    {
        if (quest is { IsGateway: true }) GoTo(quest, canvas, quest.LeadsTo(Page));
        else Selected = quest;
    }

    /// <summary>Takes the quests that unlocked onto the open page as seen; they stay <see cref="IsFresh"/> while it is
    /// open.</summary>
    public void MarkSeen()
    {
        if (IsOpen && _log is { } log) QuestPageStatus.MarkSeen(log, Data, Page, _fresh);
    }

    /// <summary>Whether the quest was new to the player when it came up on the open page.</summary>
    public bool IsFresh(QuestType quest) => _fresh.Contains(quest.Index);

    public void BeginPress(Vector2 canvas)
    {
        PressAt = canvas;
        _pressPan = new Vector2(Camera.PanX, Camera.PanY);
        Dragging = false;
    }

    /// <summary>Follows the held pointer at <paramref name="point"/>: past the threshold the press pans the book by the
    /// pointer's travel, as far as the page's quests stay in sight.</summary>
    public void TrackPress(Vector2 point, Vector2 canvas)
    {
        if (PressAt is not { } start) return;
        if (!Dragging && Vector2.Distance(start, point) < QuestConfig.DragThreshold) return;
        Dragging = true;
        PanFrom(_pressPan, point - start, canvas);
    }

    /// <summary>Pans the open page as a drag of <paramref name="travel"/> canvas units would.</summary>
    public void PanBy(Vector2 travel, Vector2 canvas) => PanFrom(new Vector2(Camera.PanX, Camera.PanY), travel, canvas);

    private void PanFrom(Vector2 from, Vector2 travel, Vector2 canvas)
    {
        var pan = QuestBookLayout.PannedBy(from, travel, Camera.Zoom);
        Camera.PanX = pan.X;
        Camera.PanY = pan.Y;
        KeepInSight(canvas);
    }

    /// <summary>Zooms the open page by <paramref name="factor"/> about <paramref name="point"/>.</summary>
    public void ZoomAbout(Vector2 point, Vector2 canvas, float factor)
    {
        QuestBookLayout.ZoomAbout(Camera, point, canvas, factor);
        KeepInSight(canvas);
    }

    public void EndPress()
    {
        PressAt = null;
        Dragging = false;
    }
}
