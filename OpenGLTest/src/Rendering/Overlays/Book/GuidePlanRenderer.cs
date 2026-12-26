using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.UI;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using static VoxelEngine.Rendering.Overlays.Book.BookPageKit;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>
/// A structure's page as a plan: what it does, the blocks it takes, one layer of it seen from above with its front at the
/// foot of the page, and the slider that goes through the layers from the ground up, as the wiki shows it. A structure
/// whose blocks were not all obtained shows only its name and what is asked. Render thread only.
/// </summary>
internal sealed class GuidePlanRenderer(UIRenderer ui, BookPageKit kit)
{
    private const float MaterialsTop = 38f;

    internal void Draw(GuideView view, GuideEntry entry, bool planOpen, Vector2 canvas, float texel, float time)
    {
        var page = BookMenuLayout.RightPage(canvas);
        var pattern = entry.Pattern!;
        kit.Heading(entry.Name, page);
        var top = page.Top + HeadPx + 12f;
        if (!planOpen)
        {
            kit.Wrapped("You have not held every block this is built of yet. Once you have, its plan is drawn here.",
                page.Left, top, page.Size.X, BodyPx, Faded);
            return;
        }
        if (pattern.Anchor.Description is { } use) kit.Wrapped(use, page.Left, top, page.Size.X, SmallPx, Ink);
        DrawMaterials(pattern, page.Left, page.Right, canvas, texel, time);
        DrawLayer(pattern, view.Layer, canvas, texel, time);
        DrawSlider(pattern, view.Layer, canvas, texel);
    }

    private void DrawMaterials(MultiblockPattern pattern, float left, float right, Vector2 canvas, float texel, float time)
    {
        var y = BookMenuLayout.Point(canvas, 0f, MaterialsTop).Y;
        foreach (var material in pattern.Materials)
        {
            var name = Inventory.DisplayName(material.Id);
            Row(material.Id, material.Optional > 0
                ? $"{material.Required} {name}, up to {material.Optional} more inside"
                : $"{material.Required} {name}");
        }
        // The found part goes in last, by a click on the finished blocks
        if (pattern.Anchor.MultiblockFitting is { } fitting) Row(fitting.ItemId, $"then fit 1 {Inventory.DisplayName(fitting.ItemId)}");
        return;

        void Row(ushort id, string text)
        {
            ui.DrawIdIcon(new Vector2(left + 5f * texel, y), 9f * texel, id, 0f, time);
            kit.Line(text, left + 12f * texel, y, right - left - 12f * texel, SmallPx, Ink);
            y += 11f * texel;
        }
    }

    private void DrawLayer(MultiblockPattern pattern, int layer, Vector2 canvas, float texel, float time)
    {
        for (var back = 0; back < pattern.Size; back++)
        for (var right = 0; right < pattern.Size; right++)
        {
            var cell = pattern.CellAt(right, layer, back);
            var rect = GuideLayout.PlanCell(canvas, right, back, pattern.Size);
            ui.DrawRect(rect.Center, rect.Size, Faded);
            ui.DrawRect(rect.Center, rect.Size - new Vector2(texel), cell.Optional ? Paper : PaperShade);
            // The inside of a shell may stay empty: its block is drawn small
            ui.DrawIdIcon(rect.Center, rect.Size.X * (cell.Optional ? 0.4f : 0.78f), cell.Id, 0f, time);
        }
        using var _ = ui.UseFont(UiFont.Body);
        var foot = GuideLayout.PlanFoot(canvas);
        ui.DrawTextCentered("front", foot.X, foot.Y, kit.Px(SmallPx), Faded);
    }

    private void DrawSlider(MultiblockPattern pattern, int layer, Vector2 canvas, float texel)
    {
        var track = GuideLayout.Slider(canvas);
        ui.DrawRect(track.Center, new Vector2(track.Size.X, 2f * texel), Faded);
        for (var i = 0; i < pattern.Size; i++)
            ui.DrawRect(GuideLayout.Knob(canvas, i, pattern.Size).Center, new Vector2(texel, 5f * texel), Faded);
        var knob = GuideLayout.Knob(canvas, layer, pattern.Size);
        ui.DrawRect(knob.Center, knob.Size, Ink);
        ui.DrawRect(knob.Center, knob.Size - new Vector2(2f * texel), ui.IsHovered(knob.Center, knob.Size) ? Mark : Paper);
        using var _ = ui.UseFont(UiFont.Body);
        var name = layer == 0 ? ", on the ground" : layer == pattern.Size - 1 ? ", the top" : "";
        ui.DrawTextCentered($"Layer {layer + 1} of {pattern.Size}{name}", track.Center.X, track.Bottom + 4f * texel, kit.Px(SmallPx), Ink);
    }
}
