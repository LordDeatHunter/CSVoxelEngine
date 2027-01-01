using System;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Logistics;
using Xunit;
using static VoxelEngine.Tests.Simulation.Arcana.ArcanaWorksRig;

namespace VoxelEngine.Tests.Simulation.Arcana;

/// <summary>The orb table in a live world.</summary>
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
    private void PipeToChest()
    {
        var (x, y, z) = PipeCell;
        _rig.World.Set(x, y, z, Block("item_pipe"));
        _rig.World.Set(x + 1, y, z, Block("wooden_chest"));
        _rig.World.World.Stations.Pipes.Ports.Set(PipeCell, West, SideRole.Input);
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

        _rig.World.World.Stations.Pipes.Update(PipeConfig.TransferSeconds, _rig.World.Manager, _rig.World.World.Stations.Chests, _rig.World.World.Stations.Machines,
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
}
