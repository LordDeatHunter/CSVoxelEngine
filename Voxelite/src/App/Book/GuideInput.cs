using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.Guide;

namespace VoxelEngine.App.Book;

/// <summary>
/// The mouse and keyboard on the guide's pages, the same in both books: a section turned to, the search typed, a thing
/// chosen, the plan turned and its slider dragged, its notes turned to, and the structure shown in the world or stopped.
/// Everything it changes is the page's own state (<see cref="GuideView"/>) and the local outline, so nothing here is sent.
/// Main thread only.
/// </summary>
internal sealed class GuideInput(GuideView view, TextFieldKeys keys)
{
    private bool _slides;
    // Where the pointer last was while it turns the plan
    private Vector2? _turnsFrom;

    /// <summary>What <paramref name="point"/> lands on.</summary>
    internal GuideHit HitAt(World w, Vector2 point, Vector2 canvas) =>
        GuideLayout.HitAt(point, canvas, view, GuideView.IsPlanOpen(view.Chosen, w.Inventory));

    /// <summary>A left press: the slider or the plan takes the pointer.</summary>
    internal void Press(World w, Vector2 point, Vector2 canvas)
    {
        var hit = HitAt(w, point, canvas);
        view.Searching = hit.Kind == GuideHitKind.Search;
        _slides = hit.Kind == GuideHitKind.Slider;
        _turnsFrom = hit.Kind == GuideHitKind.Plan ? point : null;
        if (_slides) view.ShowLayer(hit.Index);
    }

    /// <summary>A left release, wherever the pointer went: lets go of the slider or the plan; false when neither was held.</summary>
    internal bool EndDrag()
    {
        var held = _slides || _turnsFrom != null;
        _slides = false;
        _turnsFrom = null;
        return held;
    }

    /// <summary>A left click let go; true when the book should close, for the structure to be seen.</summary>
    internal bool Release(World w, Vector2 point, Vector2 canvas)
    {
        var hit = HitAt(w, point, canvas);
        switch (hit.Kind)
        {
            case GuideHitKind.Section:
                view.Turn(GuideCatalog.Sections[hit.Index]);
                break;
            case GuideHitKind.Entry:
                view.Choose(view.Listed[hit.Index]);
                break;
            case GuideHitKind.Notes:
                view.ShowsNotes = !view.ShowsNotes;
                break;
            case GuideHitKind.ShowInWorld:
                return ToggleGhost(w);
        }
        return false;
    }

    /// <summary>Shows the chosen structure in the world, or stops showing it; true when it is shown now.</summary>
    internal bool ToggleGhost(World w)
    {
        if (!GuideView.IsPlanOpen(view.Chosen, w.Inventory) || view.Chosen?.Pattern is not { } pattern) return false;
        if (w.Ghost.Pattern?.Anchor.Id == pattern.Anchor.Id)
        {
            w.Ghost.Cancel();
            return false;
        }
        w.Ghost.Show(pattern);
        return true;
    }

    /// <summary>Every frame the pages are up: a dragged slider or plan follows the pointer.</summary>
    internal void Update(World w, Vector2? pointer, Vector2 canvas)
    {
        if (_slides && pointer is { } at && view.Chosen?.Pattern is { } pattern)
            view.ShowLayer(GuideLayout.LayerAt(canvas, at.X, pattern.Size.Y));
        if (_turnsFrom is { } last && pointer is { } now)
        {
            view.DragPlan((now - last) / BookMenuLayout.Scale(canvas));
            _turnsFrom = now;
        }
        view.Refresh(w.Inventory);
    }

    /// <summary>A pressed key while the search is typed: Enter leaves the field, the rest edit.</summary>
    internal void HandleKey(Key key)
    {
        if (key is Key.Enter or Key.KeypadEnter) view.Searching = false;
        else keys.TryHandle(view.Search, key, upDownJump: true, out _);
    }
}
