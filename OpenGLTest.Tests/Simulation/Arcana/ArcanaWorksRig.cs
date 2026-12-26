using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Arcana;

/// <summary>
/// Arcana works standing in a live world: an alembic placed for real (its glass written above it), and a gas pipe from its
/// glass east and down to an orb table two cells beside it.
/// </summary>
internal sealed class ArcanaWorksRig : IDisposable
{
    public ArcanaWorksRig()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        World = new SupportTestWorld();
        var y = World.Top + 1;
        World.Load(4, y, 4);
        Assert.True(World.Place(Block("alembic"), new Vector3(2, y - 1, 4), Vector3.UnitY));
        Assert.Equal(Block("alembic_upper"), World.IdAt(2, y + 1, 4));
        Assert.True(World.Place(Block("gas_pipe"), new Vector3(2, y + 1, 4), Vector3.UnitX));
        Assert.True(World.Place(Block("gas_pipe"), new Vector3(3, y + 1, 4), -Vector3.UnitY));
        World.Set(4, y, 4, Block("orb_table"));
        AlembicCell = (2, y, 4);
        TableCell = (4, y, 4);
        Works.Alembics.Ensure(AlembicCell, Block("alembic"));
        Works.OrbTables.Ensure(TableCell, Block("orb_table"));
        Outlet = new RecordingArcanaOutlet(World.World.Pipes.Ports);
    }

    public SupportTestWorld World { get; }
    public RecordingArcanaOutlet Outlet { get; }
    public (int X, int Y, int Z) AlembicCell { get; }
    public (int X, int Y, int Z) TableCell { get; }

    public ArcanaWorks Works => World.World.Works;
    public AlembicState Alembic => Works.Alembics.StateAt(AlembicCell)!;
    public OrbTableState Table => Works.OrbTables.StateAt(TableCell)!;

    public static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
    public static ushort Item(string name) => ContentRegistry.RequireItem(name).Id;

    /// <summary>The plain empty orb.</summary>
    public static ushort EmptyOrb => InventoryOrbLedger.IdOf(OrbItem.Empty(1))!.Value;

    /// <summary>Plain gas of the base aspect at <paramref name="index"/>.</summary>
    public static ArcanaOrb Gas(int index) => new(ArcanaRegistry.Catalog.Base[index], 1);

    /// <summary>The orb filled with <paramref name="gas"/>.</summary>
    public static ushort FilledOrb(ArcanaOrb gas) => InventoryOrbLedger.IdOf(OrbItem.Filled(gas))!.Value;

    public void Run(float seconds, bool steamed = false, float step = 0.1f)
    {
        for (var t = 0f; t < seconds; t += step)
            Works.Update(step, World.Manager, _ => steamed ? SteamReach.Steams : SteamReach.NoBoiler, Outlet);
    }

    /// <summary>Runs long enough for the pipes to carry <paramref name="units"/> of gas and an infusion that gets no more to
    /// give up.</summary>
    public void RunFor(int units) => Run((units / (float)ArcanaWorksConfig.GasUnitsPerTransfer + 2f) * ArcanaWorksConfig.GasTransferSeconds
                                         + ArcanaWorksConfig.InfuseGraceSeconds * 2f);

    /// <summary>Puts <paramref name="count"/> plain empty orbs on the table and sets it to <paramref name="aspect"/>.</summary>
    public void Load(int count, ArcanaAspect aspect)
    {
        Assert.Equal(count, Works.OrbTables.TryLoad(TableCell, Block("orb_table"), EmptyOrb, count));
        Works.OrbTables.Pick(TableCell, Block("orb_table"), aspect);
    }

    /// <summary>Presses INFUSE; whether it was taken.</summary>
    public bool Infuse() => Works.TryInfuse(World.Manager, TableCell, true);

    /// <summary>The orbs there are, wherever they went: on the table, dropped and in <paramref name="elsewhere"/>.</summary>
    public int Orbs(ArcanaOrb gas, int elsewhere = 0) => Table.EmptyCount + (Table.FillingTier > 0 ? 1 : 0) + Table.Filled.Count
        + Outlet.CountOf(EmptyOrb) + Outlet.CountOf(FilledOrb(gas)) + Outlet.Instances.Count + elsewhere;

    /// <summary>The units of <paramref name="gas"/> there are: in the glass, the orb on the table and every filled orb,
    /// dropped ones and <paramref name="elsewhere"/> more included.</summary>
    public int Units(ArcanaOrb gas, int elsewhere = 0) => Alembic.Gas.AmountOf(gas)
        + (Table.Filling.Aspect == gas.Aspect ? Table.Filling.Amount : 0)
        + (Table.Filled.Count(id => id == FilledOrb(gas)) + Outlet.CountOf(FilledOrb(gas)) + elsewhere) * OrbItem.Capacity(gas.Tier);

    public void Dispose() => World.Dispose();
}
