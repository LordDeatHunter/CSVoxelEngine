using System;
using System.Collections.Generic;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Chest;

/// <summary>
/// The state of the chest panel, GL-free: whether a chest is open, which one, what it holds (the live state in
/// singleplayer, the server's last snapshot of it on a client; null while a client waits for the first answer) and
/// the panel's own search field and scroll. The panel is drawn beside the [E] inventory list
/// (<c>ChestCardRenderer</c>), and what a click does is <c>ChestInput</c>. Owned by <see cref="World"/>.
/// </summary>
public sealed class ChestView
{
    // A lantern's fuel has a field of its own, so a search kept from the chests never hides it
    private readonly SearchFieldState _chestSearch = new();
    private readonly SearchFieldState _fuelSearch = new();
    private readonly List<int> _rows = [];
    private int _rowsVersion = -1;
    private string _rowsQuery = "";
    private ChestState? _rowsFor;

    /// <summary>Whether a chest panel is up (it owns part of the mouse while it is).</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Null for a chest, 0 for a placed lantern, positive for the held lantern instance.</summary>
    public int? LanternInstance { get; private set; }
    public Simulation.Lanterns.LanternState? LanternFuel { get; private set; }

    public void ShowLantern((int X, int Y, int Z) cell, int instance, Simulation.Lanterns.LanternState? fuel)
    {
        Show(ChestTarget.AtCell(cell.X, cell.Y, cell.Z), "Lantern fuel", fuel?.Storage);
        LanternInstance = instance;
        LanternFuel = fuel;
    }

    public void SetLantern(Simulation.Lanterns.LanternState fuel)
    {
        LanternFuel = fuel;
        Contents = fuel.Storage;
    }

    /// <summary>The open chest: a chest block at a cell, a cart's chest or a mount's.</summary>
    public ChestTarget Target { get; private set; }

    /// <summary>The cell of the open chest block or lantern (meaningless for a cart's or a mount's chest).</summary>
    public (int X, int Y, int Z) Cell => Target.Cell;

    /// <summary>The cell of the chest block this player is looking into, or null while no panel is up or it is a cart's or a mount's:
    /// the local viewer the chest lids count (<c>ChestLids.Update</c>).</summary>
    public (int X, int Y, int Z)? OpenCell => IsOpen && LanternInstance == null && Target.IsBlock ? Cell : null;

    /// <summary>The panel title (the chest block's name).</summary>
    public string Title { get; private set; } = "";

    /// <summary>What the chest holds, or null while the server has not answered.</summary>
    public ChestState? Contents { get; private set; }

    /// <summary>The chest side's search field: it filters the chest's rows by name. A chest's query stays for the next
    /// chest opened, like the [E] list's; a lantern's starts empty every time.</summary>
    public SearchFieldState Search => LanternInstance == null ? _chestSearch : _fuelSearch;

    /// <summary>Canvas pixels the chest's rows are scrolled by; the draw and the hit-test clamp on read.</summary>
    public float ScrollOffset { get; set; }

    /// <summary>The panel's open and close easing, stepped by the UI pass.</summary>
    public PanelTransition Transition { get; } = new();

    /// <summary>Opens the panel on a chest with what it holds (null to wait for the server).</summary>
    public void Show(ChestTarget target, string title, ChestState? contents)
    {
        LanternInstance = null;
        LanternFuel = null;
        IsOpen = true;
        Target = target;
        Title = title;
        Contents = contents;
        _fuelSearch.Clear();
        ScrollOffset = 0f;
    }

    /// <summary>Takes the server's newest snapshot of the open chest.</summary>
    public void SetContents(ChestState? contents) => Contents = contents;

    /// <summary>Closes the panel and forgets the contents; the chest search stays.</summary>
    public void Close()
    {
        LanternInstance = null;
        LanternFuel = null;
        IsOpen = false;
        Contents = null;
        ScrollOffset = 0f;
    }

    /// <summary>Back to a fresh state when a world is opened or closed.</summary>
    public void ResetForNewWorld()
    {
        Close();
        _chestSearch.Clear();
        Transition.Reset();
    }

    /// <summary>
    /// The slot indices the list shows: the non-empty slots whose name contains the search query (case-insensitive),
    /// sorted by name like the [E] list (the fuller stack first, then slot order). Only the list is sorted, never the
    /// chest. Cached until the contents or the query change.
    /// </summary>
    public IReadOnlyList<int> Rows()
    {
        var chest = Contents;
        if (chest == null)
        {
            _rows.Clear();
            _rowsFor = null;
            return _rows;
        }
        var query = Search.IsEmpty ? "" : Search.Query.Trim();
        if (ReferenceEquals(_rowsFor, chest) && _rowsVersion == chest.Version && _rowsQuery == query)
            return _rows;

        _rows.Clear();
        for (var i = 0; i < chest.SlotCount; i++)
            if (chest[i].IsNamed(query))
                _rows.Add(i);
        _rows.Sort((a, b) =>
        {
            var name = string.Compare(chest[a].Name, chest[b].Name, StringComparison.OrdinalIgnoreCase);
            if (name != 0) return name;
            var count = chest[b].Count.CompareTo(chest[a].Count);
            return count != 0 ? count : a.CompareTo(b);
        });
        _rowsFor = chest;
        _rowsVersion = chest.Version;
        _rowsQuery = query;
        return _rows;
    }
}
