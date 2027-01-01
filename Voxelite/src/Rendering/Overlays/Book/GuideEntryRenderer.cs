using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.UI;
using VoxelEngine.UI.Guide;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.Rendering.Overlays.Book.BookPageKit;

namespace VoxelEngine.Rendering.Overlays.Book;

/// <summary>
/// The page of one block, item or creature (or a structure's notes): its name, its picture beside what it is, then what
/// <see cref="GuideNotes"/> writes of it from the first line scrolled to, equipment's numbers as bars and a studied
/// thing's aspects as icons. Render thread only.
/// </summary>
internal sealed class GuideEntryRenderer(UIRenderer ui, BookPageKit kit)
{
    private const int BarPips = 10;

    private List<GuideLine> _lines = [];
    private (GuideEntry? Entry, int Known, int Creatures, int Study, bool Codex) _linesFor;

    internal void Draw(GuideView view, GuideEntry entry, Inventory inventory, bool codex, UiRect page, Vector2 canvas, float texel, float time)
    {
        var wanted = ((GuideEntry?)entry, inventory.KnownCount, inventory.Creatures.Version, inventory.Arcana.Version, codex);
        if (wanted != _linesFor)
        {
            _linesFor = wanted;
            _lines = GuideNotes.Describe(entry, inventory, codex);
        }
        kit.Heading(entry.Name, page);
        var side = 26f * texel;
        var frame = UiRect.FromTopLeft(new Vector2(page.Left, page.Top + HeadPx + 10f), new Vector2(side));
        ui.DrawRect(frame.Center, frame.Size, Faded);
        ui.DrawRect(frame.Center, frame.Size - new Vector2(2f * texel), PaperShade);
        GuidePageRenderer.DrawPicture(ui, entry, frame.Center, 21f * texel, time);
        if (_lines.Count > 0 && _lines[0].Kind == GuideLineKind.Kind)
            kit.Wrapped(_lines[0].Text, frame.Right + 4f * texel, frame.Top + 2f * texel, page.Right - frame.Right - 4f * texel, BodyPx, Faded);

        // A structure's buttons stand under its notes
        var bottom = entry.Pattern != null ? GuideLayout.ShowButton(canvas).Top - 2f * texel : page.Bottom;
        var top = frame.Bottom + 3f * texel;
        DrawLines(view, entry, UiRect.FromTopLeft(new Vector2(page.Left, top), new Vector2(page.Size.X, bottom - top)), texel);
    }

    private void DrawLines(GuideView view, GuideEntry entry, UiRect area, float texel)
    {
        var top = area.Top;
        var first = _lines.Count > 0 && _lines[0].Kind == GuideLineKind.Kind ? 1 : 0;
        // The last line stays free for the word that there is more
        var foot = area.Bottom - SmallPx - 4f;
        view.HasMoreLines = false;
        for (var i = first + view.Line; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var height = HeightOf(line, area.Size.X, texel);
            if (top + height > foot && i > first + view.Line)
            {
                view.HasMoreLines = true;
                kit.Line("Scroll for more", area.Left, area.Bottom - SmallPx * 0.5f, area.Size.X, SmallPx, Faded);
                return;
            }
            DrawLine(line, entry, area, top, texel);
            top += height;
        }
    }

    private float HeightOf(in GuideLine line, float width, float texel) => line.Kind switch
    {
        GuideLineKind.Stat => 5f * texel,
        GuideLineKind.Aspects => 14f * texel,
        GuideLineKind.Foods => 9f * texel,
        GuideLineKind.Heading => BodyPx + 16f,
        GuideLineKind.Faint => kit.HeightOf(line.Text, width, SmallPx) + 5f,
        _ => kit.HeightOf(line.Text, width, BodyPx) + 5f,
    };

    private void DrawLine(in GuideLine line, GuideEntry entry, UiRect area, float top, float texel)
    {
        switch (line.Kind)
        {
            case GuideLineKind.Stat:
                DrawBar(line.Stat, area, top + 2.5f * texel, texel);
                break;
            case GuideLineKind.Aspects:
                DrawAspects(entry, area, top + 7f * texel, texel);
                break;
            case GuideLineKind.Foods:
                DrawFood(line.Food, area.Left, area.Size.X * 0.5f, top + 4.5f * texel, texel);
                if (line.OtherFood != 0)
                    DrawFood(line.OtherFood, area.Left + area.Size.X * 0.5f, area.Size.X * 0.5f, top + 4.5f * texel, texel);
                break;
            case GuideLineKind.Heading:
                using (ui.UseFont(UiFont.Display))
                    ui.DrawText(line.Text, new Vector2(area.Left, top + 6f), kit.Px(BodyPx), Mark);
                break;
            case GuideLineKind.Faint:
                kit.Wrapped(line.Text, area.Left, top, area.Size.X, SmallPx, Faded);
                break;
            default:
                kit.Wrapped(line.Text, area.Left, top, area.Size.X, BodyPx, Ink);
                break;
        }
    }

    // A food's icon and its name, in half the page
    private void DrawFood(ushort id, float left, float width, float centerY, float texel)
    {
        ui.DrawIdIcon(new Vector2(left + 4f * texel, centerY), 8f * texel, id, 0f, 0f);
        kit.Line(Inventory.DisplayName(id), left + 9f * texel, centerY, width - 10f * texel, SmallPx, Ink);
    }

    // A number as ten pips, as many full as its share of the best known (never none), its amount behind them
    private void DrawBar(in GuideStat stat, UiRect area, float centerY, float texel)
    {
        const float labelWidth = 34f;
        const float pip = 3f;
        const float gap = 1f;
        kit.Line(stat.Label, area.Left, centerY, (labelWidth - 1f) * texel, SmallPx, Ink);
        var full = Math.Clamp((int)MathF.Round(stat.Share * BarPips), 1, BarPips);
        for (var i = 0; i < BarPips; i++)
        {
            var center = new Vector2(area.Left + (labelWidth + i * (pip + gap) + pip * 0.5f) * texel, centerY);
            ui.DrawRect(center, new Vector2(pip, 3f) * texel, i < full ? full == BarPips ? Mark : Faded : PaperShade);
        }
        var left = area.Left + (labelWidth + BarPips * (pip + gap) + 1f) * texel;
        kit.Line(stat.Value, left, centerY, area.Right - left, SmallPx, Ink);
    }

    private void DrawAspects(GuideEntry entry, UiRect area, float centerY, float texel)
    {
        if (entry.Thing is not { } thing) return;
        var carried = ArcanaSources.ForThing(thing);
        if (carried.Count == 0) return;
        var stride = MathF.Min(23f * texel, area.Size.X / carried.Count);
        var left = area.Left;
        foreach (var amount in carried)
        {
            ui.AspectIcons.Draw(amount.Aspect, new Vector2(left + 5.5f * texel, centerY), 11f * texel);
            kit.Line($"x{amount.Amount}", left + 12f * texel, centerY, stride - 12f * texel, SmallPx, Ink);
            left += stride;
        }
    }
}
