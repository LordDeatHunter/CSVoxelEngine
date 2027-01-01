using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Waypoints;

/// <summary>
/// The waypoint UI over the [M] map screen, GL-free: the popup that makes a waypoint at a block or edits one, and the
/// searched list of them all, nearest first. It changes the player's <see cref="WaypointBook"/>;
/// <c>WaypointRenderer</c> draws it and <c>WaypointInput</c> drives it.
/// </summary>
public sealed class WaypointView
{
    private readonly List<WaypointRow> _rows = [];
    // The page the popup goes back to
    private WaypointPage _from;

    public WaypointPage Page { get; private set; }

    public bool IsOpen => Page != WaypointPage.Closed;

    /// <summary>Whether one of its text fields has the keyboard: the popup's always, the search field once clicked.</summary>
    public bool HasFocusedField => Page == WaypointPage.Edit || (Page == WaypointPage.List && Listing.SearchFocused);

    /// <summary>The popup's name field.</summary>
    public TextFieldState Name { get; } = new(WaystoneNames.MaxLength);

    /// <summary>The popup's color, an index into <see cref="WaypointPalette"/>.</summary>
    public byte Color { get; set; }

    /// <summary>The block the popup's waypoint marks.</summary>
    public (int X, int Y, int Z) Block { get; private set; }

    /// <summary>The waypoint the popup edits, or null while it makes a new one.</summary>
    public int? Editing { get; private set; }

    /// <summary>Whether the name holds something to save.</summary>
    public bool CanConfirm => WaystoneNames.TrySanitize(Name.Text, out _);

    /// <summary>The list's search field and scroll.</summary>
    public SearchListState Listing { get; } = new();

    /// <summary>The list's rows as of the last <see cref="Refresh"/>.</summary>
    public IReadOnlyList<WaypointRow> Rows => _rows;

    /// <summary>The waypoint whose X was clicked once; a second click deletes it, a click on anything else lets it be.</summary>
    public int? Armed { get; set; }

    /// <summary>Opens the popup for a new waypoint at a block, with a name and color no last one has, the name selected so
    /// typing replaces it.</summary>
    public void BeginCreate(WaypointBook book, int x, int y, int z)
    {
        Editing = null;
        OpenPopup(book.NextName(), book.NextColor(), (x, y, z));
    }

    /// <summary>Opens the popup on a waypoint; false for the death waypoint and one that is gone.</summary>
    public bool BeginEdit(WaypointBook book, int id)
    {
        if (book.Find(id) is not { IsDeath: false } waypoint) return false;
        Editing = id;
        OpenPopup(waypoint.Name, waypoint.Color, (waypoint.X, waypoint.Y, waypoint.Z));
        return true;
    }

    private void OpenPopup(string name, byte color, (int X, int Y, int Z) block)
    {
        _from = Page;
        Page = WaypointPage.Edit;
        Listing.SearchFocused = false;
        Armed = null;
        Name.Set(name);
        Name.SelectAll();
        Color = color;
        Block = block;
    }

    /// <summary>CREATE or SAVE: false, with the popup left up, for a name with nothing in it or a full book.</summary>
    public bool Confirm(WaypointBook book)
    {
        if (Page != WaypointPage.Edit
            || !WaypointShare.TryClean(Name.Text, Color, Block.X, Block.Y, Block.Z, out var waypoint)) return false;
        if (Editing is { } id) book.Edit(id, waypoint.Name, waypoint.Color);
        else if (book.Create(waypoint) != WaypointAdd.Added) return false;
        Back();
        return true;
    }

    /// <summary>The WAYPOINTS button: the list, from its top with nothing searched.</summary>
    public void OpenList()
    {
        Listing.Reset();
        Armed = null;
        Page = WaypointPage.List;
    }

    /// <summary>Escape: a typed-in search field gives the keyboard back, the popup goes back to where it was opened from,
    /// the list closes. False when nothing was up.</summary>
    public bool Back()
    {
        switch (Page)
        {
            case WaypointPage.Closed:
                return false;
            case WaypointPage.List when Listing.SearchFocused:
                Listing.SearchFocused = false;
                return true;
            case WaypointPage.Edit:
                Page = _from == WaypointPage.List ? WaypointPage.List : WaypointPage.Closed;
                return true;
            default:
                Close();
                return true;
        }
    }

    public void Close()
    {
        Page = WaypointPage.Closed;
        _from = WaypointPage.Closed;
        Armed = null;
        Listing.SearchFocused = false;
    }

    /// <summary>A click on a waypoint's X: the first arms it, the second deletes it.</summary>
    public void ClickDelete(WaypointBook book, int id)
    {
        if (Armed != id)
        {
            Armed = id;
            return;
        }
        Armed = null;
        book.Delete(id);
    }

    /// <summary>Rebuilds <see cref="Rows"/>: the waypoints whose name matches the search, nearest to
    /// <paramref name="feet"/> first. <paramref name="realm"/> is the realm of a block.</summary>
    public void Refresh(WaypointBook book, Vector3 feet, Func<int, int, int, WaystoneRealm> realm)
    {
        _rows.Clear();
        foreach (var waypoint in book.Items)
        {
            if (!SearchListState.Matches(waypoint.Name, Listing.Search.Query)) continue;
            var away = Vector3.Distance(feet, new Vector3(waypoint.X + 0.5f, waypoint.Y, waypoint.Z + 0.5f));
            _rows.Add(new WaypointRow(waypoint, realm(waypoint.X, waypoint.Y, waypoint.Z), (int)MathF.Round(away)));
        }
        _rows.Sort((a, b) => a.Distance != b.Distance
            ? a.Distance.CompareTo(b.Distance)
            : a.Waypoint.Id.CompareTo(b.Waypoint.Id));
    }
}
