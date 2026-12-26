using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.UI.Guide;

namespace VoxelEngine.App.Book;

/// <summary>
/// The mouse and keyboard on the guide's pages, the same in both books: a section turned to, the search typed, a thing
/// chosen, the plan's slider dragged, its notes turned to, and the structure shown in the world or stopped. Everything
/// it changes is the page's own state (<see cref="GuideView"/>) and the local outline, so nothing here is sent.
/// Main thread only.
/// </summary>
internal sealed class GuideInput(GuideView view, TextFieldKeys keys)
{
    private bool _slides;

    /// <summary>What <paramref name="point"/> lands on.</summary>
    internal GuideHit HitAt(World w, Vector2 point, Vector2 canvas) =>
        GuideLayout.HitAt(point, canvas, view, GuideView.IsPlanOpen(view.Chosen, w.Inventory));

    /// <summary>A left press: the slider takes the pointer.</summary>
    internal void Press(World w, Vector2 point, Vector2 canvas)
    {
        var hit = HitAt(w, point, canvas);
        view.Searching = hit.Kind == GuideHitKind.Search;
        _slides = hit.Kind == GuideHitKind.Slider;
        if (_slides) view.ShowLayer(hit.Index);
    }

    /// <summary>A left release; true when the book should close, for the structure to be seen.</summary>
    internal bool Release(World w, Vector2 point, Vector2 canvas)
    {
        var slid = _slides;
        _slides = false;
        if (slid) return false;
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

    /// <summary>Every frame the pages are up: a dragged slider follows the pointer.</summary>
    internal void Update(World w, Vector2? pointer, Vector2 canvas)
    {
        if (_slides && pointer is { } at && view.Chosen?.Pattern is { } pattern)
            view.ShowLayer(GuideLayout.LayerAt(canvas, at.X, pattern.Size));
        view.Refresh(w.Inventory);
    }

    /// <summary>A pressed key while the search is typed: Enter leaves the field, the rest edit.</summary>
    internal void HandleKey(Key key)
    {
        if (key is Key.Enter or Key.KeypadEnter) view.Searching = false;
        else keys.TryHandle(view.Search, key, upDownJump: true, out _);
    }
}
