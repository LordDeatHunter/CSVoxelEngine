using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.DevStudio.Widgets;

/// <summary>
/// The scrolled slots of one list in the studio's left panel, GL-free but for its scrollbar: square slots for icons or wide
/// rows for names, filled with the entries a search lets through. It scrolls by whole rows and keeps its place while
/// another section is shown.
/// </summary>
internal sealed class StudioGrid
{
    private const float Gap = 6f;
    private const float ScrollbarW = 6f;

    private readonly List<(UiRect Rect, int Entry)> _slots = [];
    private UiRect _track;
    private int _columns = 1;
    private int _visibleRows = 1;
    private int _count;
    private float _stride;
    private int? _reveal;

    /// <summary>The slots the last layout put on screen, each with the entry it shows.</summary>
    internal IReadOnlyList<(UiRect Rect, int Entry)> Slots => _slots;

    /// <summary>The first row on screen.</summary>
    internal int Scroll { get; private set; }

    private int MaxScroll => Math.Max(0, (_count + _columns - 1) / _columns - _visibleRows);

    /// <summary>Lays out as many columns of <paramref name="size"/> squares as <paramref name="view"/> holds for the
    /// first <paramref name="count"/> of <paramref name="entries"/>, or for the entries 0 and up without one.</summary>
    internal void LayoutSquares(UiRect view, float size, int count, IReadOnlyList<int>? entries)
    {
        var room = view.Size.X - ScrollbarW - Space.Xs;
        Place(view, new Vector2(size), Math.Max(1, (int)((room + Gap) / (size + Gap))), count, entries);
    }

    /// <summary>Lays out <paramref name="columns"/> of rows <paramref name="height"/> tall across <paramref name="view"/>,
    /// filled as <see cref="LayoutSquares"/> is.</summary>
    internal void LayoutRows(UiRect view, int columns, float height, int count, IReadOnlyList<int>? entries)
    {
        var room = view.Size.X - ScrollbarW - Space.Xs;
        Place(view, new Vector2((room - (columns - 1) * Gap) / columns, height), columns, count, entries);
    }

    private void Place(UiRect view, Vector2 slot, int columns, int count, IReadOnlyList<int>? entries)
    {
        _slots.Clear();
        _columns = columns;
        _count = count;
        _stride = slot.Y + Gap;
        _visibleRows = Math.Max(1, (int)((view.Size.Y + Gap) / _stride));
        ScrollToRevealed(entries);
        Scroll = Math.Clamp(Scroll, 0, MaxScroll);
        // The scrollbar keeps its own column at the view's right edge
        _track = UiRect.FromTopLeft(new Vector2(view.Right - ScrollbarW, view.Top),
            new Vector2(ScrollbarW, _visibleRows * _stride - Gap));

        var gridWidth = columns * slot.X + (columns - 1) * Gap;
        var left = view.Left + (view.Size.X - ScrollbarW - Space.Xs - gridWidth) * 0.5f;
        var first = Scroll * columns;
        for (var i = first; i < Math.Min(count, first + _visibleRows * columns); i++)
        {
            var (row, column) = Math.DivRem(i - first, columns);
            _slots.Add((UiRect.FromTopLeft(
                new Vector2(left + column * (slot.X + Gap), view.Top + row * _stride), slot), entries?[i] ?? i));
        }
    }

    /// <summary>Scrolls <paramref name="entry"/> into view at the next layout, for a selection no click made.</summary>
    internal void Reveal(int entry) => _reveal = entry;

    private void ScrollToRevealed(IReadOnlyList<int>? entries)
    {
        if (_reveal is not { } entry) return;
        _reveal = null;
        for (var i = 0; i < _count; i++)
        {
            if ((entries?[i] ?? i) != entry) continue;
            var row = i / _columns;
            if (row < Scroll || row >= Scroll + _visibleRows) Scroll = row;
            return;
        }
    }

    internal void ScrollBy(int rows) => Scroll = Math.Clamp(Scroll + rows, 0, MaxScroll);

    internal void ScrollToTop() => Scroll = 0;

    /// <summary>The entry in the slot under <paramref name="point"/>, or null.</summary>
    internal int? EntryAt(Vector2 point)
    {
        foreach (var (rect, entry) in _slots)
            if (rect.Contains(point))
                return entry;
        return null;
    }

    /// <summary>The bar beside the slots, drawn only when there is something to scroll.</summary>
    internal void DrawScrollbar(UIRenderer ui)
    {
        var rows = (_count + _columns - 1) / _columns;
        ui.Bevel.Scrollbar(_track, rows * _stride - Gap, _track.Size.Y, Scroll * _stride);
    }
}
