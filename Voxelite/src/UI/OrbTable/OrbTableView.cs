using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.UI.AmountMenu;
using VoxelEngine.UI.Book;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.OrbTable;

/// <summary>
/// The orb table screen's state, GL-free: the table it is open on and, as the world last showed them
/// (<see cref="Refresh"/>), the gases to pick from with the ones the pipes deliver first, the table's orbs and gas, why it
/// cannot infuse and the orbs the player carries. Nothing here is predicted: a client shows what the server's snapshots
/// say, so every player at the table sees the same. What a click does is <c>OrbTableInput</c>, what is drawn
/// <c>OrbTableScreenRenderer</c>.
/// </summary>
public sealed class OrbTableView
{
    private readonly List<ArcanaAspect> _picks = [];
    private readonly HashSet<ArcanaAspect> _piped = [];
    private readonly List<OrbTableStack> _filled = [];
    private readonly List<OrbTableStack> _carried = [];
    private ArcanaStudy? _study;

    public bool IsOpen { get; private set; }

    /// <summary>The table's cell.</summary>
    public (int X, int Y, int Z) Cell { get; private set; }

    public PanelTransition Transition { get; } = new();

    /// <summary>The screen's own "how many?" popup.</summary>
    public AmountMenuView Amount { get; } = new();

    /// <summary>The gases to pick from: the ones the pipes deliver now, then the rest, each base before fused.</summary>
    public IReadOnlyList<ArcanaAspect> Picks => _picks;

    /// <summary>How many of <see cref="Picks"/>, from the first, the pipes deliver now.</summary>
    public int Piped => _piped.Count;

    /// <summary>The gas the table is set to, or null.</summary>
    public ArcanaAspect? Aspect { get; private set; }

    /// <summary>The tier of the orb in the cradle, 0 for none, and its gas.</summary>
    public int FillingTier { get; private set; }

    public OrbFillComponent Filling { get; private set; }

    /// <summary>The tier of the orb INFUSE fills, or 0 without one.</summary>
    public int NextTier { get; private set; }

    /// <summary>The table's empty orbs.</summary>
    public OrbTableStack Empties { get; private set; }

    public bool Infusing { get; private set; }

    /// <summary>Why INFUSE cannot start.</summary>
    public InfuseBlock Block { get; private set; }

    /// <summary>Whether the pipes hold the picked gas, but of the tier the orb does not take.</summary>
    public bool OtherTierPiped { get; private set; }

    /// <summary>The filled orbs waiting on the table by kind, as many kinds as the shelf shows.</summary>
    public IReadOnlyList<OrbTableStack> Filled => _filled;

    /// <summary>The orbs the player carries that the table fills, as many kinds as the shelf shows.</summary>
    public IReadOnlyList<OrbTableStack> Carried => _carried;

    /// <summary>Whether INFUSE does something: it stops a running infusion, or can start one.</summary>
    public bool InfuseReady => Infusing || Block == InfuseBlock.None;

    public void Open((int X, int Y, int Z) cell)
    {
        Cell = cell;
        IsOpen = true;
    }

    public void Close()
    {
        IsOpen = false;
        Amount.Close();
    }

    /// <summary>Shows the table as it is now: its <paramref name="state"/> (null for one nobody has used), the highest tier it
    /// fills, the gases its pipes deliver, why it cannot infuse, and what the player carries and has learned.</summary>
    public void Refresh(OrbTableState? state, int tableTier, HashSet<ArcanaOrb> gases, InfuseBlock block, Inventory inventory,
        bool creative)
    {
        // In creative every aspect shows, as on the circle screen
        _study = creative ? null : inventory.Arcana;
        Aspect = state?.Aspect;
        FillingTier = state?.FillingTier ?? 0;
        Filling = state?.Filling ?? default;
        NextTier = state?.NextTier ?? 0;
        Empties = new OrbTableStack(state?.EmptyId ?? 0, state?.EmptyCount ?? 0);
        Infusing = state?.Infusing == true;
        Block = block;
        OtherTierPiped = Aspect != null && NextTier > 0 && gases.Contains(new ArcanaOrb(Aspect, 3 - NextTier));
        SortPicks(gases);

        _filled.Clear();
        if (state != null)
            foreach (var (id, count) in DropManager.Piles(state.Filled))
                if (_filled.Count < OrbTableLayout.FilledWells) _filled.Add(new OrbTableStack(id, count));
        ListCarried(inventory, tableTier);
    }

    private void SortPicks(HashSet<ArcanaOrb> gases)
    {
        _piped.Clear();
        foreach (var gas in gases) _piped.Add(gas.Aspect);
        _picks.Clear();
        var catalog = ArcanaRegistry.Catalog;
        AddPicks(catalog.Base, piped: true);
        AddPicks(catalog.Fused, piped: true);
        AddPicks(catalog.Base, piped: false);
        AddPicks(catalog.Fused, piped: false);
    }

    private void AddPicks(IReadOnlyList<ArcanaAspect> aspects, bool piped)
    {
        foreach (var aspect in aspects)
            if (_piped.Contains(aspect) == piped) _picks.Add(aspect);
    }

    // The empty orbs by tier, then the partly filled ones
    private void ListCarried(Inventory inventory, int tableTier)
    {
        _carried.Clear();
        for (var tier = 1; tier <= tableTier; tier++)
            if (InventoryOrbLedger.IdOf(OrbItem.Empty(tier)) is { } id && inventory.CountFor(id) is var count and > 0)
                _carried.Add(new OrbTableStack(id, count));
        foreach (var stack in inventory.Tools)
        {
            if (_carried.Count >= OrbTableLayout.ShelfWells) return;
            var tier = OrbFillFrames.PartialTierOf(stack.DefinitionId);
            if (tier == 0 || tier > tableTier) continue;
            _carried.Add(new OrbTableStack(stack.DefinitionId, 1, stack.InstanceId,
                stack.Has<OrbFillComponent>() ? stack.Get<OrbFillComponent>() : default));
        }
    }

    /// <summary>How far the player's study of <paramref name="aspect"/> has come.</summary>
    public AspectStage StageOf(ArcanaAspect aspect) =>
        _study == null ? AspectStage.Learned : BookAspectNotes.Stage(_study, aspect);

    /// <summary>The gas of <paramref name="aspect"/> in words, without naming an aspect the player has never met.</summary>
    public string GasName(ArcanaAspect aspect, int tier = 1)
    {
        var name = StageOf(aspect) == AspectStage.Unknown ? "unknown gas" : $"{aspect.Name} gas";
        return tier == 2 ? "greater " + name : name;
    }

    /// <summary>The one line under INFUSE: what the table does, or why it does nothing.</summary>
    public string Status
    {
        get
        {
            if (Infusing) return "Infusing one orb. Press again to stop.";
            switch (Block)
            {
                case InfuseBlock.NoAspect:
                    return "No gas is picked. Pick one on the left.";
                case InfuseBlock.OutputFull:
                    return $"The output is full: {ArcanaWorksConfig.TableFilledCap} orbs wait for the item pipe.";
                case InfuseBlock.OtherGas:
                    var held = GasName(Filling.Aspect!);
                    return $"The orb holds {held}. Take it off, or pick {held}.";
                case InfuseBlock.NoOrb:
                    return "There is no empty orb on the table.";
                case InfuseBlock.NoGas when OtherTierPiped:
                    return $"The pipes hold {GasName(Aspect!, 3 - NextTier)}, which needs {(NextTier == 1 ? "a greater" : "a plain")} orb.";
                case InfuseBlock.NoGas:
                    return $"No {GasName(Aspect!, NextTier)} in the pipes.";
                default:
                    return FillingTier > 0 ? "Ready to go on filling the orb." : "Ready to fill one orb.";
            }
        }
    }

    /// <summary>What the line under the pointer says of a hit, or null for nothing.</summary>
    public string? TipOf(OrbTableHit hit)
    {
        switch (hit.Kind)
        {
            case OrbTableHitKind.Pick:
                var aspect = _picks[hit.Index];
                var known = StageOf(aspect) switch
                {
                    AspectStage.Unknown => "An aspect you have not met yet",
                    AspectStage.InProgress => $"{aspect.Name} (not learned yet)",
                    _ => aspect.Name,
                };
                return hit.Index < Piped ? known + ", in the pipes now" : known;
            case OrbTableHitKind.Cradle when FillingTier > 0:
                return "Take the orb off with its gas";
            case OrbTableHitKind.Empties:
                return Empties.Count > 0 ? $"{Inventory.DisplayName(Empties.Id)} x{Empties.Count}: take off" : "No empty orbs on the table";
            case OrbTableHitKind.Filled:
                return $"{Inventory.DisplayName(_filled[hit.Index].Id)} x{_filled[hit.Index].Count}: waits for the item pipe";
            case OrbTableHitKind.Carried:
                var stack = _carried[hit.Index];
                return stack.Fill.Aspect is { } gas
                    ? $"{Inventory.DisplayName(stack.Id)}, {GasName(gas)} {stack.Fill.Amount}: put on"
                    : $"{Inventory.DisplayName(stack.Id)} x{stack.Count}: put on";
            default:
                return null;
        }
    }
}
