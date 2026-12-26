using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Logistics;
using Xunit;
using static VoxelEngine.Tests.Simulation.Arcana.ArcanaWorksRig;

namespace VoxelEngine.Tests.Simulation.Arcana;

/// <summary>
/// The orb table in a live world: it takes gas only while it infuses, one press fills one orb and stops, a run-dry
/// infusion keeps the partly filled orb for the next press, and a full orb waits for an item pipe that draws from the
/// table or pops out. No orb and no unit of gas is made or lost by any of it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OrbTableWorldTests : IDisposable
{
    private const int West = 2;

    private readonly ArcanaWorksRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private ArcanaWorks Works => _rig.Works;
    private OrbTableState Table => _rig.Table;

    private (int X, int Y, int Z) PipeCell => (_rig.TableCell.X + 1, _rig.TableCell.Y, _rig.TableCell.Z);

    // An item pipe drawing from the table's east side into a chest
    private ChestStateProbe PipeToChest()
    {
        var (x, y, z) = PipeCell;
        _rig.World.Set(x, y, z, Block("item_pipe"));
        _rig.World.Set(x + 1, y, z, Block("wooden_chest"));
        _rig.World.World.Pipes.Ports.Set(PipeCell, West, SideRole.Input);
        return new ChestStateProbe(_rig, (x + 1, y, z));
    }

    // The chest at the pipe's far end, and one tick of the item pipes into it
    private sealed class ChestStateProbe(ArcanaWorksRig rig, (int X, int Y, int Z) cell)
    {
        private ChunkManager Manager => rig.World.Manager;

        public int CountOf(ushort id) => rig.World.World.Chests.Open(Manager, cell.X, cell.Y, cell.Z)!.CountOf(id);

        public void Carry() => rig.World.World.Pipes.Update(PipeConfig.TransferSeconds, Manager, rig.World.World.Chests,
            rig.World.World.Machines, rig.World.World.DropSpawner);
    }

    [Fact]
    public void ATableTakesNoGasUntilItIsToldToInfuse()
    {
        var gas = Gas(0);
        _rig.Alembic.Gas.Add(gas, 40);
        _rig.Load(1, gas.Aspect);
        _rig.RunFor(40);
        Assert.Equal(40, _rig.Alembic.Gas.AmountOf(gas));
        Assert.Equal(0, Table.FillingTier);
    }

    [Fact]
    public void OnePressFillsOneOrbWithItsGasAloneAndStops()
    {
        var (gas, other) = (Gas(0), Gas(1));
        var orb = OrbItem.Capacity(1);
        _rig.Alembic.Gas.Add(gas, orb + orb / 2);
        _rig.Alembic.Gas.Add(other, 30);
        _rig.Load(3, gas.Aspect);
        var (orbs, units) = (_rig.Orbs(gas), _rig.Units(gas));

        Assert.True(_rig.Infuse());
        // A second player's press while it runs starts no second orb
        Assert.True(_rig.Infuse());
        for (var i = 0; i < 2 * orb / ArcanaWorksConfig.GasUnitsPerTransfer; i++)
        {
            _rig.Run(ArcanaWorksConfig.GasTransferSeconds, step: ArcanaWorksConfig.GasTransferSeconds);
            Assert.Equal((orbs, units), (_rig.Orbs(gas), _rig.Units(gas)));
        }

        Assert.False(Table.Infusing);
        Assert.Equal(1, _rig.Outlet.CountOf(FilledOrb(gas)));
        Assert.Equal((2, 0), (Table.EmptyCount, Table.FillingTier));
        Assert.Equal(orb / 2, _rig.Alembic.Gas.AmountOf(gas));
        Assert.Equal(30, _rig.Alembic.Gas.AmountOf(other));
    }

    [Fact]
    public void GasRunningOutKeepsThePartialOrbAndTheNextPressFinishesIt()
    {
        var gas = Gas(0);
        var orb = OrbItem.Capacity(1);
        _rig.Alembic.Gas.Add(gas, orb / 2);
        _rig.Load(2, gas.Aspect);
        Assert.True(_rig.Infuse());
        _rig.RunFor(orb / 2);

        Assert.False(Table.Infusing);
        Assert.Equal((gas.Aspect, orb / 2), (Table.Filling.Aspect, Table.Filling.Amount));
        // Nothing to go on with yet
        Assert.False(_rig.Infuse());

        // New gas alone does not start it again; a press does, on the same orb
        _rig.Alembic.Gas.Add(gas, orb);
        _rig.RunFor(orb);
        Assert.Equal(orb / 2, Table.Filling.Amount);
        Assert.True(_rig.Infuse());
        _rig.RunFor(orb);
        Assert.Equal(1, _rig.Outlet.CountOf(FilledOrb(gas)));
        Assert.Equal(1, Table.EmptyCount);
        Assert.Equal(orb / 2, _rig.Alembic.Gas.AmountOf(gas));
    }

    [Fact]
    public void APressNamesTheFirstThingInItsWay()
    {
        var (gas, other) = (Gas(0), Gas(1));
        InfuseBlock Blocked()
        {
            var block = Works.BlockOf(_rig.World.Manager, _rig.TableCell);
            Assert.Equal(block == InfuseBlock.None, _rig.Infuse());
            Assert.Equal(block == InfuseBlock.None, Table.Infusing);
            Works.TryInfuse(_rig.World.Manager, _rig.TableCell, false);
            return block;
        }

        Assert.Equal(InfuseBlock.NoAspect, Blocked());
        Works.OrbTables.Pick(_rig.TableCell, Block("orb_table"), gas.Aspect);
        Assert.Equal(InfuseBlock.NoOrb, Blocked());
        _rig.Load(1, gas.Aspect);
        Assert.Equal(InfuseBlock.NoGas, Blocked());
        _rig.Alembic.Gas.Add(other, 5);
        Assert.Equal(InfuseBlock.NoGas, Blocked());
        _rig.Alembic.Gas.Add(gas, 20);
        Assert.Equal(InfuseBlock.None, Blocked());

        // The orb keeps the gas it has when another is picked, and takes no second one
        Assert.True(_rig.Infuse());
        _rig.RunFor(20);
        var held = Table.Filling;
        Works.OrbTables.Pick(_rig.TableCell, Block("orb_table"), other.Aspect);
        Assert.Equal(InfuseBlock.OtherGas, Blocked());
        Assert.Equal(held, Table.Filling);
    }

    [Fact]
    public void PickingAnotherGasStopsTheInfusionAndLosesNothing()
    {
        var gas = Gas(0);
        _rig.Alembic.Gas.Add(gas, 50);
        _rig.Load(1, gas.Aspect);
        Assert.True(_rig.Infuse());
        _rig.Run(ArcanaWorksConfig.GasTransferSeconds * 3f);
        var units = _rig.Units(gas);
        Assert.True(Table.Filling.Amount > 0);
        Works.OrbTables.Pick(_rig.TableCell, Block("orb_table"), Gas(1).Aspect);
        Assert.False(Table.Infusing);
        _rig.RunFor(50);
        Assert.Equal(units, _rig.Units(gas));
    }

    [Fact]
    public void AFullOrbGoesIntoAPipeThatDrawsFromTheTable()
    {
        var gas = Gas(0);
        _rig.Alembic.Gas.Add(gas, OrbItem.Capacity(1));
        _rig.Load(1, gas.Aspect);
        var chest = PipeToChest();
        Assert.True(_rig.Infuse());
        _rig.RunFor(OrbItem.Capacity(1));
        Assert.Equal(FilledOrb(gas), Assert.Single(Table.Filled));

        chest.Carry();
        Assert.Empty(Table.Filled);
        Assert.Equal(1, chest.CountOf(FilledOrb(gas)));
        Assert.Equal(0, _rig.Outlet.CountOf(FilledOrb(gas)));
    }

    [Fact]
    public void OrbsABackedUpPipeCannotTakeWaitOnTheTableUntilItIsFull()
    {
        var gas = Gas(0);
        _rig.Load(1, gas.Aspect);
        _rig.Alembic.Gas.Add(gas, 20);
        PipeToChest();
        // What stands at the pipe's far end takes no orbs
        _rig.World.Set(PipeCell.X + 1, PipeCell.Y, PipeCell.Z, Block("branch_pile"));
        for (var i = 0; i < ArcanaWorksConfig.TableFilledCap; i++) Table.Filled.Add(FilledOrb(gas));
        var waiting = Table.Filled.Count;

        _rig.World.World.Pipes.Update(PipeConfig.TransferSeconds, _rig.World.Manager, _rig.World.World.Chests, _rig.World.World.Machines,
            _rig.World.World.DropSpawner);
        _rig.Run(1f);
        Assert.Equal(waiting, Table.Filled.Count);
        Assert.Equal(InfuseBlock.OutputFull, Works.BlockOf(_rig.World.Manager, _rig.TableCell));
        Assert.False(_rig.Infuse());

        // One taken off by hand makes room
        Assert.Equal(1, Works.OrbTables.TakeFilled(_rig.TableCell, FilledOrb(gas), 1));
        Assert.True(_rig.Infuse());

        // The pipe gone, they all pop out
        _rig.World.Set(PipeCell.X, PipeCell.Y, PipeCell.Z, 0);
        _rig.Run(0.1f);
        Assert.Empty(Table.Filled);
        Assert.Equal(waiting - 1, _rig.Outlet.CountOf(FilledOrb(gas)));
    }

    [Fact]
    public void APipeThatOnlyBringsOrbsIsNoWayOutForThem()
    {
        var (x, y, z) = PipeCell;
        _rig.World.Set(x, y, z, Block("item_pipe"));
        _rig.World.World.Pipes.Ports.Set(PipeCell, West, SideRole.Output);
        Table.Filled.Add(FilledOrb(Gas(0)));
        _rig.Run(0.1f);
        Assert.Empty(Table.Filled);
        Assert.Equal(1, _rig.Outlet.CountOf(FilledOrb(Gas(0))));
    }

    [Fact]
    public void ATakenPartialOrbCarriesItsGasAndFillsOnWhenSetBack()
    {
        var gas = Gas(0);
        _rig.Alembic.Gas.Add(gas, 20);
        _rig.Load(1, gas.Aspect);
        Assert.True(_rig.Infuse());
        _rig.Run(ArcanaWorksConfig.GasTransferSeconds * 2f, step: ArcanaWorksConfig.GasTransferSeconds);
        var held = Table.Filling.Amount;
        Assert.InRange(held, 1, 19);

        var partial = Works.OrbTables.TakePartial(_rig.TableCell)!;
        var fill = partial.Get<OrbFillComponent>();
        Assert.Equal((gas.Aspect, held), (fill.Aspect, fill.Amount));
        Assert.Equal(1, OrbFillFrames.PartialTierOf(partial.DefinitionId));
        Assert.Equal((0, false), (Table.FillingTier, Table.Infusing));

        // Put back on a table set to another gas, it sets the table to its own
        Works.OrbTables.Pick(_rig.TableCell, Block("orb_table"), Gas(1).Aspect);
        Assert.True(Works.OrbTables.TryLoadPartial(_rig.TableCell, Block("orb_table"), 1, fill));
        Assert.False(Works.OrbTables.TryLoadPartial(_rig.TableCell, Block("orb_table"), 1, fill));
        Assert.True(_rig.Infuse());
        _rig.RunFor(20);
        Assert.Equal(20, Table.Filling.Amount);
    }

    [Fact]
    public void ABrokenTableDropsEveryOrbWithItsGas()
    {
        var gas = Gas(0);
        _rig.Alembic.Gas.Add(gas, 30);
        _rig.Load(3, gas.Aspect);
        Assert.True(_rig.Infuse());
        _rig.RunFor(30);
        _rig.World.Set(_rig.TableCell.X, _rig.TableCell.Y, _rig.TableCell.Z, 0);
        _rig.Run(0.1f);
        Assert.Null(Works.OrbTables.StateAt(_rig.TableCell));
        Assert.Equal(2, _rig.Outlet.CountOf(EmptyOrb));
        Assert.Equal(new OrbFillComponent(gas.Aspect, 30), Assert.Single(_rig.Outlet.Instances).Get<OrbFillComponent>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARightClickPutsAnOrbOnAndOpensTheScreenWithAnythingElse(bool sneaking)
    {
        var player = _rig.World.Player;
        var (x, y, z) = _rig.TableCell;
        player.Aim(new Vector3(x + 0.5f, y + 2.5f, z + 0.5f), -Vector3.UnitY);
        player.Context.RemoteSneaking = sneaking;
        RightClickOutcome Click()
        {
            Assert.True(_rig.World.World.TryUseSelected(World.InteractionReach, player.Context, out var outcome));
            return outcome;
        }

        player.Inventory.Import(new PlayerSaveData.InventoryData());
        Assert.Equal(RightClickOutcome.OrbTable, Click());
        Assert.Equal(new Vector3(x, y, z), _rig.World.World.RightClick.LastOrbTableCell);

        player.Inventory.Add(EmptyOrb, 2);
        Assert.True(player.Inventory.PickBlock(EmptyOrb));
        Assert.Equal(RightClickOutcome.Station, Click());
        Assert.Equal((2, 0), (Table.EmptyCount, player.Inventory.CountFor(EmptyOrb)));
        // The hand is empty again, and the click takes nothing off
        Assert.Equal(RightClickOutcome.OrbTable, Click());
        Assert.Equal(2, Table.EmptyCount);
    }

    [Fact]
    public void TheGasesOnOfferAreTheOnesThePipesDeliver()
    {
        var gas = Gas(0);
        _rig.Alembic.Gas.Add(gas, 5);
        Assert.Equal(gas, Assert.Single(Works.GasAt(_rig.World.Manager, _rig.TableCell)));

        // Not through a pipe that is gone
        _rig.World.Set(_rig.TableCell.X - 1, _rig.TableCell.Y, _rig.TableCell.Z, 0);
        Assert.Empty(Works.GasAt(_rig.World.Manager, _rig.TableCell));
    }
}
