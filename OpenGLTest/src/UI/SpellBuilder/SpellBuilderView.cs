using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.SpellBuilder;

/// <summary>
/// State of the spell workbench the spell table opens: whether it is open, the known runes each shelf offers,
/// the reagents held, the spell on the circle (one <see cref="SpellBuilderStage"/> per stage, the active one
/// shown), the rune or reagent being dragged and the staff slot it binds into. A stage that carries a payload
/// rune always has a stage behind it to fill (up to the staff's limit) and one that loses its payload rune
/// loses the stages behind it. GL-free and main thread only; owned by <see cref="Program"/>, changed by the
/// arcana input and only read by its renderer. <see cref="Version"/> moves on every change to the spell, the
/// stage or the slot, which keys the cached design, keys and stats, so a steady frame allocates nothing.
/// </summary>
public sealed class SpellBuilderView
{
    private static readonly IReadOnlyList<SpellPart> NoParts = Array.Empty<SpellPart>();

    private readonly IReadOnlyList<SpellPart>[] _shelves = [NoParts, NoParts, NoParts, NoParts];
    // Each shelf's first shown row, by shelf index (clamped on read, so a shelf that shrank never shows past its end)
    private readonly int[] _shelfRow = new int[SpellBuilderCatalog.Shelves.Length];
    private readonly List<SpellPart> _reagents = new();
    private readonly List<SpellBuilderStage> _stages = [new SpellBuilderStage()];
    private int _maxStages = SpellConfig.MaxStages;

    // What the shelves were last built from; Refresh rebuilds when any of it changed.
    private bool _invalid = true;
    private bool _builtCreative;
    private int _builtKnownVersion;
    private Inventory? _builtInventory;

    private SpellDesign _design = new([]);
    private string[] _keys = [];
    private int _designVersion = -1;
    private SpellStats _stats;
    private int _statsVersion = -1;
    private StaffItem? _statsStaff;

    public bool IsOpen { get; set; }

    /// <summary>The panel's open and close easing, stepped by the UI pass.</summary>
    public PanelTransition Transition { get; } = new();

    /// <summary>The staff slot BIND and CLEAR act on.</summary>
    public int Slot { get; private set; }

    /// <summary>The stage the circle shows and runes are socketed into.</summary>
    public int Stage { get; private set; }

    /// <summary>The spell's stages, first to last; never empty.</summary>
    public IReadOnlyList<SpellBuilderStage> Stages => _stages;

    /// <summary>The stage the circle shows.</summary>
    public SpellBuilderStage Active => _stages[Stage];

    /// <summary>The rune or reagent being dragged, from a shelf or out of a socket.</summary>
    public PointerDrag<SpellPart> Drag { get; } = new();

    /// <summary>Whether the last <see cref="Refresh"/> was for a creative player, who knows every rune and binds reagents for free.</summary>
    public bool Creative => _builtCreative;

    /// <summary>Moves on every change to the spell, the active stage or the slot.</summary>
    public int Version { get; private set; }

    /// <summary>The known parts the shelf of <paramref name="kind"/> offers, as of the last <see cref="Refresh"/>.</summary>
    public IReadOnlyList<SpellPart> Shelf(SpellPartKind kind) =>
        (int)kind < _shelves.Length ? _shelves[(int)kind] : NoParts;

    /// <summary>How many tiles shelf <paramref name="shelf"/> draws: its known parts, and the ones still to be
    /// discovered as blanks after them.</summary>
    public int ShelfTiles(int shelf)
    {
        var kind = SpellBuilderCatalog.Shelves[shelf];
        return Math.Max(Shelf(kind).Count, SpellBuilderCatalog.Total(kind));
    }

    /// <summary>The first row shelf <paramref name="shelf"/> shows (<see cref="SpellBuilderLayout.MaxShelfRow"/>
    /// at most).</summary>
    public int ShelfFirstRow(int shelf) =>
        Math.Clamp(_shelfRow[shelf], 0, SpellBuilderLayout.MaxShelfRow(ShelfTiles(shelf)));

    /// <summary>Scrolls shelf <paramref name="shelf"/> by <paramref name="rows"/> rows (positive is down), within its
    /// tiles.</summary>
    public void ScrollShelf(int shelf, int rows) =>
        _shelfRow[shelf] = Math.Clamp(ShelfFirstRow(shelf) + rows, 0, SpellBuilderLayout.MaxShelfRow(ShelfTiles(shelf)));

    /// <summary>The reagents the player holds enough of to bind (<see cref="SpellBuilderCatalog.HeldReagents"/>), as of the last <see cref="Refresh"/>.</summary>
    public IReadOnlyList<SpellPart> Reagents => _reagents;

    /// <summary>
    /// What <paramref name="point"/> lands on (<see cref="SpellBuilderLayout.HitAt"/>) with the shelves, stages
    /// and reagents this view shows for <paramref name="staff"/>.
    /// </summary>
    public SpellBuilderHit HitAt(Vector2 point, Vector2 canvas, StaffItem staff) =>
        SpellBuilderLayout.HitAt(point, canvas, shelf => Shelf(SpellBuilderCatalog.Shelves[shelf]).Count, staff.Slots,
            _stages.Count, _reagents.Count, staff.ReagentSockets, ShelfFirstRow);

    /// <summary>The rune or reagent <paramref name="hit"/> names: a shelf tile's, a held reagent's, or what sits in a socket; null for anything else.</summary>
    public SpellPart? PartAt(SpellBuilderHit hit) => hit.Kind switch
    {
        SpellBuilderHitKind.Part => Shelf(SpellBuilderCatalog.Shelves[hit.Column])[hit.Index],
        SpellBuilderHitKind.Reagent => _reagents[hit.Index],
        SpellBuilderHitKind.Socket => Active.At((SpellSocketKind)hit.Column, hit.Index),
        _ => null,
    };

    /// <summary>
    /// Rebuilds the held reagents in place, and the shelves when the view was invalidated (a new view,
    /// <see cref="Reset"/>, <see cref="Invalidate"/>), when <paramref name="creative"/> or
    /// <paramref name="inventory"/> differs from the last rebuild, or when the inventory's
    /// <see cref="Inventory.KnownPartsVersion"/> moved; a shelf rebuild also drops every socketed rune the
    /// player no longer knows.
    /// </summary>
    public void Refresh(Inventory inventory, bool creative)
    {
        SpellBuilderCatalog.HeldReagents(inventory, creative, _reagents);
        if (!_invalid && creative == _builtCreative && ReferenceEquals(inventory, _builtInventory)
            && inventory.KnownPartsVersion == _builtKnownVersion)
            return;

        foreach (var kind in SpellBuilderCatalog.Shelves)
            _shelves[(int)kind] = SpellBuilderCatalog.Known(kind, inventory, creative);
        _invalid = false;
        _builtCreative = creative;
        _builtInventory = inventory;
        _builtKnownVersion = inventory.KnownPartsVersion;

        var dropped = false;
        foreach (var stage in _stages)
            dropped |= stage.RemoveAll(part => !KnownSpellParts.Knows(inventory, part, creative));
        if (dropped) Changed();
    }

    /// <summary>
    /// A click on a shelf tile or a held reagent: sockets <paramref name="part"/> into the active stage, or
    /// takes it out when it is already there.
    /// </summary>
    public void Toggle(SpellPart part)
    {
        if (!Active.Remove(part)) Active.Add(part);
        Changed();
    }

    /// <summary>A drop on the circle: sockets <paramref name="part"/> into the active stage (replacing the one of its kind).</summary>
    public void Place(SpellPart part)
    {
        Active.Add(part);
        Changed();
    }

    /// <summary>Takes <paramref name="part"/> out of the active stage; nothing changes when it is not there.</summary>
    public void Remove(SpellPart part)
    {
        if (Active.Remove(part)) Changed();
    }

    /// <summary>Shows stage <paramref name="stage"/> on the circle (clamped to the stages there are).</summary>
    public void SelectStage(int stage)
    {
        Stage = Math.Clamp(stage, 0, _stages.Count - 1);
        Version++;
    }

    /// <summary>The spell on the workbench, every stage of it. Cached per <see cref="Version"/>.</summary>
    public SpellDesign Design()
    {
        if (_designVersion == Version) return _design;

        var stages = new List<List<SpellPart>>(_stages.Count);
        foreach (var stage in _stages)
        {
            var parts = new List<SpellPart>();
            stage.AppendParts(parts);
            stages.Add(parts);
        }
        _design = new SpellDesign(stages);
        _keys = _design.Keys();
        _designVersion = Version;
        return _design;
    }

    /// <summary>The keys of <see cref="Design"/>, what a bind sends. Cached per <see cref="Version"/>.</summary>
    public string[] PartKeys()
    {
        Design();
        return _keys;
    }

    /// <summary>
    /// What the spell compiles to against <paramref name="staff"/>'s tags, stage limit and reagent sockets.
    /// Cached on the <see cref="Version"/> and the staff.
    /// </summary>
    public SpellStats StatsFor(StaffItem staff)
    {
        if (_statsVersion == Version && ReferenceEquals(_statsStaff, staff)) return _stats;

        _stats = Design().Compile(staff.AllowedTags, staff.MaxStages, staff.ReagentSockets);
        _statsVersion = Version;
        _statsStaff = staff;
        return _stats;
    }

    /// <summary>
    /// Points BIND and CLEAR at <paramref name="slot"/> (clamped to the staff's slots). A bound slot loads its
    /// spell onto the circle (keys that no longer resolve are skipped) and shows its first stage; an unbound
    /// one keeps what is there, so one spell can be bound into several slots.
    /// </summary>
    public void SelectSlot(int slot, StaffItem staff, in StaffComponent component)
    {
        Slot = Math.Clamp(slot, 0, Math.Max(0, staff.Slots - 1));
        _maxStages = staff.MaxStages;
        if (component.IsBound(Slot))
        {
            _stages.Clear();
            _stages.Add(new SpellBuilderStage());
            foreach (var key in component.PartsAt(Slot))
            {
                if (string.Equals(key, SpellDesign.StageSeparator, StringComparison.Ordinal))
                    _stages.Add(new SpellBuilderStage());
                else if (SpellPartRegistry.TryGetByKey(key) is { } part)
                    _stages[^1].Add(part);
            }
            Stage = 0;
        }
        Changed();
    }

    /// <summary>Empties the circle to one bare stage; the slot is kept.</summary>
    public void ClearSelection()
    {
        _stages.Clear();
        _stages.Add(new SpellBuilderStage());
        Stage = 0;
        Drag.Cancel();
        Version++;
    }

    /// <summary>Makes the next <see cref="Refresh"/> rebuild the shelves (the panel opening).</summary>
    public void Invalidate() => _invalid = true;

    /// <summary>Closed, a bare circle, slot 0, and the shelves rebuilt on the next refresh.</summary>
    public void Reset()
    {
        IsOpen = false;
        ClearSelection();
        Slot = 0;
        _maxStages = SpellConfig.MaxStages;
        _builtInventory = null;
        Array.Clear(_shelfRow);
        Invalidate();
    }

    /// <summary><see cref="Reset"/> plus the transition, when a world is opened or closed.</summary>
    public void ResetForNewWorld()
    {
        Reset();
        Transition.Reset();
    }

    // After any change to the spell: every stage that casts a payload has a stage behind it (while the staff
    // allows one more) and no stage follows one that does not, then the caches are stale
    private void Changed()
    {
        for (var i = 0; i < _stages.Count; i++)
        {
            if (_stages[i].CastsPayload)
            {
                if (i == _stages.Count - 1 && _stages.Count < _maxStages) _stages.Add(new SpellBuilderStage());
                continue;
            }
            if (i < _stages.Count - 1) _stages.RemoveRange(i + 1, _stages.Count - i - 1);
        }
        Stage = Math.Clamp(Stage, 0, _stages.Count - 1);
        Version++;
    }
}
