using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Quests;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.DevStudio;

/// <summary>The right panel's list of several selected quests: one row each with its icon and title, scrolled by the wheel
/// when it is longer than its box. Placed each frame it shows (<see cref="Place"/>), hidden otherwise.</summary>
internal sealed class QuestSelectionList
{
    private const float RowHeight = 34f;

    private ScrollViewLayout? _layout;
    private float _offset;

    public void Hide() => _layout = null;

    /// <summary>Puts <paramref name="count"/> rows in <paramref name="view"/>.</summary>
    public void Place(UiRect view, int count)
    {
        var layout = new ScrollViewLayout(view, RowHeight, count);
        _offset = layout.Clamp(_offset);
        _layout = layout;
    }

    /// <summary>The row under the point, or null.</summary>
    public int? RowAt(Vector2 point) => _layout is { } list ? list.RowAt(point, _offset) : null;

    /// <summary>The wheel over the list scrolls it by a row. False when the pointer is elsewhere.</summary>
    public bool Scroll(Vector2 point, float wheel)
    {
        if (_layout is not { } list || !list.View.Contains(point)) return false;
        _offset = list.Clamp(_offset - MathF.Sign(wheel) * RowHeight);
        return true;
    }

    /// <summary>Every row that sits whole inside the box: its icon, its title and, under the pointer, a lit background; a
    /// scrollbar along the right edge when the list is longer than the box.</summary>
    public void Draw(UIRenderer ui, IReadOnlyList<string> ids, QuestBook book, Vector2? pointer)
    {
        if (_layout is not { } list) return;
        StudioWidgets.Title(ui, $"{ids.Count} quests selected", list.View.Left, DevStudioUi.TitleY, list.View.Size.X);
        ui.ClearDepthForOverlay();
        var scrollbar = list.Overflows ? 6f : 0f;
        var (first, end) = list.VisibleRows(_offset);
        for (var row = first; row < end && row < ids.Count; row++)
        {
            var rect = list.RowRect(row, _offset);
            if (rect.Top < list.View.Top - 0.5f || rect.Bottom > list.View.Bottom + 0.5f) continue;
            var inner = rect with { Size = rect.Size - new Vector2(scrollbar + 4f, 4f) };
            inner = inner with { Center = new Vector2(rect.Left + inner.Size.X * 0.5f, rect.Center.Y) };
            ui.Bevel.Tile(inner, hovered: pointer is { } p && inner.Contains(p));
            if (!book.TryGet(ids[row], out var quest)) continue;
            ui.DrawQuestIcon(new Vector2(inner.Left + 18f, inner.Center.Y), 24f, quest, 0f);
            var title = quest.Title == quest.Id ? quest.Id : $"{quest.Title} ({quest.Id})";
            StudioWidgets.Body(ui, title, inner.Left + 36f, inner.Center.Y, inner.Size.X - 44f, Paint);
        }
        var track = UiRect.FromTopLeft(new Vector2(list.View.Right - scrollbar, list.View.Top), new Vector2(scrollbar, list.View.Size.Y));
        ui.Bevel.Scrollbar(track, list.ContentHeight, list.View.Size.Y, _offset);
    }
}
