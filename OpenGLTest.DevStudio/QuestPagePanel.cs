using System.Linq;
using System.Numerics;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.Rendering.Overlays.Widgets;
using VoxelEngine.UI.Quests;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The quest editor's page list, the same rows as the in-game book's (<see cref="QuestPageListRenderer"/>): a click opens
/// a page. While quests or a label are selected each row has two buttons beside it: MOVE takes the selection to that page
/// and GATE makes the selected quests gateways to it, or takes them off it again (lit while they are). Hidden in a book of
/// one page.
/// </summary>
internal sealed class QuestPagePanel(QuestEditorState state, Vector2 topLeft)
{
    private const float ListWidth = 240f;
    private const float ToolWidth = 64f;
    private const float FramePad = 8f;

    private QuestPageList List => new(topLeft + new Vector2(FramePad), ListWidth, state.Preview.Pages.Count);

    private bool Shown => state.Preview.Pages.Count > 1;

    private bool ToolsShown => state.SelectedQuestIds.Count > 0 || state.SelectedLabel != null;

    /// <summary>The list's right edge, where the free canvas starts.</summary>
    public float Right => Shown ? List.Bounds.Right + FramePad : topLeft.X;

    private UiRect ToolsBox
    {
        get
        {
            var list = List.Bounds;
            return UiRect.FromTopLeft(new Vector2(list.Right + FramePad, list.Top - FramePad),
                new Vector2(ToolWidth + FramePad * 2f, list.Size.Y + FramePad * 2f));
        }
    }

    // The two buttons beside a row, one over the other
    private UiRect Tool(int page, bool gate)
    {
        const float height = QuestPageList.RowHeight * 0.5f - 1f;
        var row = List.Row(page);
        return UiRect.FromTopLeft(new Vector2(ToolsBox.Left + FramePad, gate ? row.Bottom - height : row.Top),
            new Vector2(ToolWidth, height));
    }

    /// <summary>Whether the point is on the list or its buttons, which cover the canvas.</summary>
    public bool Contains(Vector2 point) =>
        Shown && (List.Bounds.Inset(-FramePad).Contains(point) || ToolsShown && ToolsBox.Contains(point));

    /// <summary>A left press. True when it was on the panel; <paramref name="said"/> is what it did, and
    /// <paramref name="moved"/> whether the selection came along to another page.</summary>
    public bool Click(Vector2 point, out string? said, out bool moved)
    {
        said = null;
        moved = false;
        if (!Contains(point)) return false;
        for (var i = 0; i < state.Preview.Pages.Count; i++)
        {
            var id = state.Preview.Pages[i].Id;
            if (List.Row(i).Contains(point)) state.OpenPage(id);
            if (!ToolsShown) continue;
            if (Tool(i, gate: false).Contains(point) && CanMoveTo(id))
            {
                said = state.MoveSelectionTo(id);
                moved = true;
                return true;
            }
            if (Tool(i, gate: true).Contains(point) && CanVisit(id)) said = state.ToggleGateway(id);
        }
        return true;
    }

    // A label moves to any page but the one it is on, which is the open one
    private bool CanMoveTo(string page) =>
        state.SelectedLabel != null ? page != state.OpenPageId : state.SelectedQuestIds.Any(id => !state.IsHome(id, page));

    private bool CanVisit(string page) => state.SelectedQuestIds.Any(id => !state.IsHome(id, page));

    // Whether GATE would take the selection off the page again
    private bool Visiting(string page) =>
        CanVisit(page) && state.SelectedQuestIds.All(id => state.IsHome(id, page) || state.StandsOn(id, page));

    public void Draw(UIRenderer ui, float time)
    {
        if (!Shown) return;
        QuestPageListRenderer.Draw(ui, List, state.Preview.Pages, state.OpenPageIndex, RowOf, time);
        if (!ToolsShown) return;
        ui.DrawPanelFrame(ToolsBox, opaque: true);
        for (var i = 0; i < state.Preview.Pages.Count; i++)
        {
            var id = state.Preview.Pages[i].Id;
            StudioWidgets.Button(ui, Tool(i, gate: false), "MOVE", CanMoveTo(id), false);
            StudioWidgets.Button(ui, Tool(i, gate: true), "GATE", CanVisit(id), Visiting(id));
        }
    }

    // How many quests the page has, its visiting gateways after a plus; marked while one of its own files has unsaved edits
    private QuestPageRow RowOf(int page)
    {
        var quests = state.Preview.Quests;
        var home = quests.Count(q => q.Page == page);
        var visiting = quests.Count(q => q.Page != page && q.PlaceOn(page) != null);
        var dirty = quests.Any(q => q.Page == page && state.IsQuestDirty(q.Id))
                    || state.Preview.Labels.Any(l => l.Page == page && state.IsLabelDirty(l.Id));
        return new QuestPageRow(visiting == 0 ? $"{home} quests" : $"{home} quests + {visiting}", false, dirty);
    }
}
