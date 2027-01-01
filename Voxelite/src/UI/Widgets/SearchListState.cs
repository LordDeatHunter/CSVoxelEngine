using System;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Widgets;

/// <summary>What a searched list (<see cref="SearchListLayout"/>) remembers, GL-free: the typed query, whether its field
/// has the keyboard and how far the rows are scrolled. Any change of the query scrolls back to the top.</summary>
public sealed class SearchListState
{
    /// <summary>The search field, which filters the rows by name (<see cref="Matches"/>).</summary>
    public SearchFieldState Search { get; } = new();

    /// <summary>Whether the search field has the keyboard (a click on it gives it, Escape takes it back).</summary>
    public bool SearchFocused { get; set; }

    /// <summary>Canvas pixels the list is scrolled by; the draw and the hit-test clamp on read.</summary>
    public float ScrollOffset { get; set; }

    /// <summary>Whether a row called <paramref name="name"/> stays for <paramref name="query"/>: it contains the query,
    /// whatever the case, or the query is blank.</summary>
    public static bool Matches(string name, string query) =>
        name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>A typed character; only a focused field takes it.</summary>
    public void Type(char c)
    {
        if (SearchFocused && Search.Text.TryAppend(c)) ScrollOffset = 0f;
    }

    /// <summary>Scrolls by a wheel turn (above 0 is toward the top) over <paramref name="rowCount"/> rows.</summary>
    public void Wheel(SearchListLayout layout, float wheelY, int rowCount) =>
        ScrollOffset = layout.ClampedOffset(
            ScrollOffset - wheelY * SearchListLayout.RowHeight * SearchListLayout.WheelStepRows, rowCount);

    public void Reset()
    {
        Search.Clear();
        SearchFocused = false;
        ScrollOffset = 0f;
    }
}
