using System;
using System.Collections.Generic;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Magic;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Codex;

/// <summary>
/// State of the codex screen the Codex Arcana opens: whether it is open, which aspect the right page shows,
/// the held items that can be studied (<see cref="Rows"/>) and the item being dragged onto the book. GL-free
/// and main thread only; owned by <see cref="Program"/>, changed by the arcana input and only read by its
/// renderer. <see cref="Refresh"/> rebuilds the rows in place, so a steady frame allocates nothing.
/// </summary>
public sealed class CodexView
{
    private readonly List<CodexRow> _rows = new();

    public bool IsOpen { get; set; }

    /// <summary>The screen's open and close easing, stepped by the UI pass.</summary>
    public PanelTransition Transition { get; } = new();

    /// <summary>The index in <see cref="AspectRegistry.All"/> of the aspect the right page shows.</summary>
    public int Aspect { get; private set; }

    /// <summary>The held item being dragged from the study strip onto the book.</summary>
    public PointerDrag<ushort> Drag { get; } = new();

    /// <summary>
    /// The held items that carry an aspect and were not studied yet, the ones with enough for a study first
    /// (each group in the inventory-independent order of the aspects' own lists), as of the last <see cref="Refresh"/>.
    /// </summary>
    public IReadOnlyList<CodexRow> Rows => _rows;

    /// <summary>Shows aspect <paramref name="index"/> on the right page (clamped to the aspects there are).</summary>
    public void SelectAspect(int index) =>
        Aspect = Math.Clamp(index, 0, Math.Max(0, AspectRegistry.All.Count - 1));

    /// <summary>
    /// Rebuilds <see cref="Rows"/> from what <paramref name="inventory"/> holds now: every unstudied aspect
    /// item it holds at least one of (every unstudied one for a <paramref name="creative"/> player, who
    /// studies for free), capped at <see cref="CodexLayout.MaxStudyTiles"/>.
    /// </summary>
    public void Refresh(Inventory inventory, bool creative)
    {
        _rows.Clear();
        AddRows(inventory, creative, ready: true);
        AddRows(inventory, creative, ready: false);
    }

    // One pass per group, so the ready rows come first without sorting (or allocating)
    private void AddRows(Inventory inventory, bool creative, bool ready)
    {
        foreach (var aspect in AspectRegistry.All)
        foreach (var item in aspect.Items)
        {
            if (_rows.Count >= CodexLayout.MaxStudyTiles) return;
            if (inventory.StudiedItems.Contains(item.Id) || Listed(item.Id)) continue;
            var have = inventory.CountFor(item.Id);
            if (have <= 0 && !creative) continue;
            var row = new CodexRow(item.Id, have, CodexStudy.CountNeeded(item.Id));
            if ((creative || row.Ready) == ready) _rows.Add(row);
        }
    }

    private bool Listed(ushort id)
    {
        foreach (var row in _rows)
            if (row.Id == id) return true;
        return false;
    }

    /// <summary>Closed, nothing dragged; the chosen aspect is kept.</summary>
    public void Reset()
    {
        IsOpen = false;
        Drag.Cancel();
        _rows.Clear();
    }

    /// <summary><see cref="Reset"/> plus the transition and the first aspect, when a world is opened or closed.</summary>
    public void ResetForNewWorld()
    {
        Reset();
        Aspect = 0;
        Transition.Reset();
    }
}
