using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Interaction.Ghosts;
using VoxelEngine.UI;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.Rendering.Overlays.Book.BookPageKit;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>
/// Draws the guide's pages into the open book, the Field Guide's and the Codex Arcana's alike (<see cref="GuideLayout"/>):
/// the section tabs on its left edge, on the left page the section's name, how much of it is known, the search field and
/// the list, and on the right page the chosen thing (<see cref="GuideEntryRenderer"/>, <see cref="GuidePlanRenderer"/>).
/// Render thread only.
/// </summary>
internal sealed class GuidePageRenderer(GL gl, UIRenderer ui, BookPageKit kit)
{
    // A structure whose blocks were not all obtained yet: its picture under paper, almost gone
    private static readonly Rgba Veil = Paper.WithAlpha(0.72f);

    // What stands on each section's tab: a block, an item, a creature and a structure
    private static readonly string[] TabThings = ["block/grass", "item/primitive_pickaxe", "slime", "block/bloomery"];

    private readonly GuideEntryRenderer _entry = new(ui, kit);
    private readonly GuidePlanRenderer _plan = new(gl, ui, kit);
    private readonly Dictionary<(int, int), string> _counts = new();
    private ushort[]? _tabIds;

    /// <summary>The section tabs, which stand behind the book's edge: drawn before the book itself.</summary>
    internal void DrawTabs(GuideView view, Vector2 canvas, float texel, in BookCovers covers, float time)
    {
        var ids = _tabIds ??= ResolveTabs();
        for (var i = 0; i < GuideCatalog.Sections.Count; i++)
        {
            var section = GuideCatalog.Sections[i];
            var tab = GuideLayout.SectionTab(canvas, i);
            var isOpen = section == view.Section;
            covers.DrawSlip(ui, tab, isOpen);
            // Clear of the strip the book covers
            var center = tab.Center - new Vector2(texel, 0f);
            if (section == GuideSection.Creatures) ui.EntityIcons.Draw(center, 13f * texel, TabThings[i]);
            else ui.DrawIdIcon(center, 13f * texel, ids[i], 0f, time);
        }
    }

    /// <summary>The two pages. <paramref name="ghost"/> is the outline shown in the world, if any.</summary>
    internal void Draw(GuideView view, Inventory inventory, MultiblockGhost ghost, bool codex, Vector2 canvas, float texel, float time)
    {
        DrawList(view, inventory, canvas, texel, time);
        var page = BookMenuLayout.RightPage(canvas);
        if (view.Chosen is not { } chosen)
        {
            DrawWelcome(view, page);
            return;
        }
        var planOpen = GuideView.IsPlanOpen(chosen, inventory);
        if (chosen.Pattern != null && !view.ShowsNotes) _plan.Draw(view, chosen, planOpen, canvas, texel, time);
        else _entry.Draw(view, chosen, inventory, codex, page, canvas, texel, time);
        if (!planOpen) return;
        kit.Button(GuideLayout.ShowButton(canvas), ghost.Pattern?.Anchor.Id == chosen.Id ? "STOP SHOWING" : "SHOW IN WORLD", texel);
        kit.Button(GuideLayout.NotesButton(canvas), view.ShowsNotes ? "PLAN" : "NOTES", texel);
    }

    private void DrawWelcome(GuideView view, UiRect page)
    {
        var (known, total) = view.CountOfAll;
        kit.Heading("Known so far", page);
        var top = page.Top + HeadPx + 18f;
        foreach (var section in GuideCatalog.Sections)
        {
            var (some, all) = view.CountOf(section);
            top = kit.Wrapped($"{GuideNotes.Title(section)}: {some} of {all}", page.Left, top, page.Size.X, BodyPx, Ink) + 4f;
        }
        top = kit.Wrapped($"In all: {known} of {total}", page.Left, top + 6f, page.Size.X, BodyPx, Mark) + 14f;
        kit.Wrapped(view.Listed.Count > 0 ? "Choose something on the left to read its page." : GuideNotes.Empty(view.Section),
            page.Left, top, page.Size.X, BodyPx, Faded);
    }

    private void DrawList(GuideView view, Inventory inventory, Vector2 canvas, float texel, float time)
    {
        var page = BookMenuLayout.LeftPage(canvas);
        kit.Heading(GuideNotes.Title(view.Section), page);
        var (known, total) = view.CountOf(view.Section);
        using (ui.UseFont(UiFont.Display))
        {
            var count = Count(known, total);
            ui.DrawText(count, new Vector2(page.Right - ui.TextWidth(count, kit.Px(BodyPx)), page.Top + 5f), kit.Px(BodyPx), Faded);
        }
        var (knownInAll, totalInAll) = view.CountOfAll;
        kit.Line($"{knownInAll} of {totalInAll} in the whole book", page.Left, page.Top + 10f * texel, page.Size.X, SmallPx, Faded);

        var search = GuideLayout.Search(canvas);
        ui.TextShadowed = true;
        ui.DrawInputField(search.Center, search.Size, view.Search, view.Searching, "Search", time);
        ui.TextShadowed = false;

        var listTop = search.Bottom + 5f * texel;
        if (view.Listed.Count == 0)
        {
            var text = known == 0 ? GuideNotes.Empty(view.Section) : "Nothing you know is called that.";
            kit.Wrapped(text, page.Left, listTop, page.Size.X, BodyPx, Faded);
            return;
        }
        GuideEntry? hovered = null;
        var first = GuideLayout.FirstShown(view.Section, view.Row);
        var slots = GuideLayout.SlotsOf(view.Section);
        for (var slot = 0; slot < slots && first + slot < view.Listed.Count; slot++)
        {
            var entry = view.Listed[first + slot];
            var cell = GuideLayout.Slot(canvas, view.Section, slot);
            var isHovered = ui.IsHovered(cell.Center, cell.Size);
            if (isHovered) hovered = entry;
            if (isHovered || entry == view.Chosen) ui.DrawRect(cell.Center, cell.Size - new Vector2(texel), PaperShade);
            if (entry.Pattern != null) DrawStructure(entry, entry.IsKnownTo(inventory), cell, texel, time);
            else DrawPicture(ui, entry, cell.Center, 12f * texel, time);
        }
        var foot = page.Bottom - 2f * texel;
        if (hovered != null) kit.Line(hovered.Name, page.Left, foot, page.Size.X, BodyPx, Ink);
        else if (view.Listed.Count > first + slots) kit.Line("Scroll for more", page.Left, foot, page.Size.X, SmallPx, Faded);
    }

    // A structure's row: its picture and name, gray until its plan can be read
    private void DrawStructure(GuideEntry entry, bool isKnown, UiRect row, float texel, float time)
    {
        var center = new Vector2(row.Left + 9f * texel, row.Center.Y);
        DrawPicture(ui, entry, center, 14f * texel, time);
        if (!isKnown) ui.DrawRect(center, new Vector2(17f * texel), Veil);
        kit.Line(entry.Name, row.Left + 20f * texel, row.Center.Y, row.Size.X - 21f * texel, BodyPx, isKnown ? Ink : Faded.WithAlpha(0.6f));
    }

    /// <summary>A thing's picture: its icon, or a creature's body.</summary>
    internal static void DrawPicture(UIRenderer ui, GuideEntry entry, Vector2 center, float size, float time)
    {
        if (entry.Creature != null) ui.EntityIcons.Draw(center, size, entry.Creature.Name);
        else ui.DrawIdIcon(center, size, entry.Id, 0f, time);
    }

    private string Count(int known, int total)
    {
        if (!_counts.TryGetValue((known, total), out var text)) _counts[(known, total)] = text = $"{known} / {total}";
        return text;
    }

    private static ushort[] ResolveTabs()
    {
        var ids = new ushort[TabThings.Length];
        for (var i = 0; i < ids.Length; i++)
            if (TabThings[i].Contains('/')) ids[i] = Content.ContentRegistry.Require(TabThings[i]);
        return ids;
    }
}
