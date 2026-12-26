using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.OrbTable;
using Xunit;

namespace VoxelEngine.Tests.UI.OrbTable;

/// <summary>
/// The orb table screen's state (<see cref="OrbTableView"/>): the gases the pipes deliver come first, base before fused,
/// an aspect the player never met is not named, INFUSE is off exactly when the table refuses it and says why, and the shelf
/// lists only orbs the table fills.
/// </summary>
public sealed class OrbTableViewTests
{
    public OrbTableViewTests() => TestContent.EnsureLoaded();

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    private static OrbTableView Shown(OrbTableState? state, HashSet<ArcanaOrb> gases, InfuseBlock block = InfuseBlock.None,
        bool creative = true, Inventory? inventory = null)
    {
        var view = new OrbTableView();
        view.Refresh(state, 1, gases, block, inventory ?? Inventory.Empty(), creative);
        return view;
    }

    [Fact]
    public void DeliveredGasesComeFirstAndBaseBeforeFusedInEachPart()
    {
        var (fused, plain) = (Catalog.Fused[^1], Catalog.Base[^1]);
        // The same aspect at two tiers is one pick
        var view = Shown(null, [new ArcanaOrb(fused, 1), new ArcanaOrb(plain, 1), new ArcanaOrb(plain, 2)]);

        Assert.Equal(2, view.Piped);
        Assert.Equal(new[] { plain, fused }, view.Picks.Take(2));
        var rest = view.Picks.Skip(2).ToList();
        Assert.Equal(rest.OrderBy(a => a.IsFused), rest);
        Assert.Equal(Catalog.All.OrderBy(a => a.Id), view.Picks.OrderBy(a => a.Id));
    }

    [Fact]
    public void AnAspectNeverMetIsNotNamed()
    {
        var aspect = Catalog.Base[0];
        var gases = new HashSet<ArcanaOrb> { new(aspect, 1) };
        var hit = new OrbTableHit(OrbTableHitKind.Pick);
        Assert.DoesNotContain(aspect.Name, Shown(null, gases, creative: false).TipOf(hit));
        Assert.Contains(aspect.Name, Shown(null, gases).TipOf(hit));
        Assert.DoesNotContain(aspect.Name, Shown(null, gases, creative: false).GasName(aspect));
    }

    [Fact]
    public void InfuseIsReadyUnlessSomethingIsInItsWayAndEveryReasonIsItsOwnLine()
    {
        var table = ContentRegistry.RequireBlock("orb_table").Id;
        var state = new OrbTableState(table)
        {
            Aspect = Catalog.Base[0], FillingTier = 1, Filling = new OrbFillComponent(Catalog.Base[1], 10),
        };
        var lines = new HashSet<string>();
        foreach (var block in Enum.GetValues<InfuseBlock>())
        {
            var view = Shown(state, [], block);
            Assert.Equal(block == InfuseBlock.None, view.InfuseReady);
            Assert.True(lines.Add(view.Status), $"{block} says what another reason says");
        }
        // A running infusion can always be stopped
        state.Infusing = true;
        Assert.True(Shown(state, [], InfuseBlock.NoGas).InfuseReady);
    }

    [Fact]
    public void TheShelfListsOnlyOrbsTheTableFills()
    {
        var inventory = Inventory.Empty();
        var (plain, greater) = (InventoryOrbLedger.IdOf(OrbItem.Empty(1))!.Value, InventoryOrbLedger.IdOf(OrbItem.Empty(2))!.Value);
        inventory.Add(plain, 4);
        inventory.Add(greater, 2);
        var partial = new ItemStack(0, ContentRegistry.RequireItem(OrbItem.PartialItemName(1)).Id);
        partial.Set(new OrbFillComponent(Catalog.Base[0], 30));
        Assert.True(inventory.AddInstance(partial));

        var carried = Shown(null, [], inventory: inventory).Carried;
        Assert.Equal(new[] { (plain, 4), (partial.DefinitionId, 1) }, carried.Select(s => (s.Id, s.Count)));
        Assert.Equal(30, carried[1].Fill.Amount);
        Assert.NotNull(inventory.GetToolStack(carried[1].InstanceId));
    }
}
