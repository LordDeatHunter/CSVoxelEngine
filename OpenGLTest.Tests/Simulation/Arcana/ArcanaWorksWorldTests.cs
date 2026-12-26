using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Power;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Arcana;

/// <summary>
/// The arcana works in a live world: an alembic placed for real (its glass written above it) smelts only while steamed
/// and releases exactly its input's aspects, pauses whole when its glass has no room for the next release, a gas pipe
/// from its glass to an orb table carries only the table's aspect with no gas made or lost on the way, the table fills
/// one orb after another and hands a half-filled one out carrying its gas, and all of it survives a save.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ArcanaWorksWorldTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly (int X, int Y, int Z) _alembic;
    private readonly (int X, int Y, int Z) _table;

    public ArcanaWorksWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        var y = _world.Top + 1;
        _world.Load(4, y, 4);
        // An alembic at (2, y, 4), a gas pipe from its glass east and down to an orb table at (4, y, 4)
        Assert.True(_world.Place(Block("alembic"), new Vector3(2, y - 1, 4), Vector3.UnitY));
        Assert.Equal(Block("alembic_upper"), _world.IdAt(2, y + 1, 4));
        Assert.True(_world.Place(Block("gas_pipe"), new Vector3(2, y + 1, 4), Vector3.UnitX));
        Assert.True(_world.Place(Block("gas_pipe"), new Vector3(3, y + 1, 4), -Vector3.UnitY));
        _world.Set(4, y, 4, Block("orb_table"));
        _alembic = (2, y, 4);
        _table = (4, y, 4);
        Works.Alembics.Ensure(_alembic, Block("alembic"));
        Works.OrbTables.Ensure(_table, Block("orb_table"));
    }

    public void Dispose() => _world.Dispose();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
    private static ushort Item(string name) => ContentRegistry.RequireItem(name).Id;

    private ArcanaWorks Works => _world.World.Works;
    private AlembicState Alembic => Works.Alembics.StateAt(_alembic)!;
    private OrbTableState Table => Works.OrbTables.StateAt(_table)!;

    private readonly List<ushort> _drops = [];

    private void Run(float seconds, bool steamed, float step = 0.1f)
    {
        for (var t = 0f; t < seconds; t += step)
            Works.Update(step, _world.Manager, _ => steamed ? SteamReach.Steams : SteamReach.NoBoiler, (id, _, n) => _drops.AddRange(Enumerable.Repeat(id, n)), (_, _) => { });
    }

    // The coal's sources at the alembic's tier, as the source data lists them
    private static Dictionary<ArcanaOrb, int> SourcesOf(ushort id, int tier) => ArcanaSources.For(id)
        .GroupBy(a => new ArcanaOrb(a.Aspect, Math.Min(a.Tier, tier)))
        .ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));

    private Dictionary<ArcanaOrb, int> GlassHolds() => Alembic.Gas.Layers
        .GroupBy(l => l.Gas).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));

    [Fact]
    public void AnAlembicSmeltsOnlyWhileSteamedAndReleasesExactlyItsInputsAspects()
    {
        var coal = Item("coal");
        Assert.Equal(2, Works.Alembics.TryInsert(_alembic, Block("alembic"), coal, 2));

        Run(ArcanaWorksConfig.SmeltSeconds * 2, steamed: false);
        Assert.Empty(Alembic.Gas.Layers);
        Assert.Equal(2, Alembic.InputCount);

        Run(ArcanaWorksConfig.SmeltSeconds + 0.2f, steamed: true);
        Assert.Equal(1, Alembic.InputCount);
        Assert.Equal(SourcesOf(coal, Alembic.Tier), GlassHolds());
    }

    [Fact]
    public void AGlassWithNoRoomForTheNextReleasePausesTheSmeltAndNothingIsLost()
    {
        var coal = Item("coal");
        var release = SourcesOf(coal, Alembic.Tier).Values.Sum();
        var filler = new ArcanaOrb(ArcanaRegistry.Catalog.All.First(a => !a.IsFused), 1);
        Assert.True(Alembic.Gas.Add(filler, Alembic.Gas.Capacity - release + 1));
        Works.Alembics.TryInsert(_alembic, Block("alembic"), coal, 1);
        var before = Alembic.Gas.Total;

        Run(ArcanaWorksConfig.SmeltSeconds * 3, steamed: true);

        Assert.True(Alembic.Full);
        Assert.Equal(1, Alembic.InputCount);
        Assert.Equal(before, Alembic.Gas.Total);

        // Room made: the paused smelt finishes and releases all of it
        Alembic.Gas.Take(filler, 1);
        Run(ArcanaWorksConfig.SmeltSeconds + 0.2f, steamed: true);
        Assert.Equal(0, Alembic.InputCount);
        Assert.False(Alembic.Full);
        Assert.Equal(Alembic.Gas.Capacity, Alembic.Gas.Total);
    }

    // Sets the table to the aspect, cycling through what its pipes offer
    private void SetTable(ArcanaAspect aspect)
    {
        var offered = Works.OfferedAt(_world.Manager, _table);
        Assert.Contains(aspect, offered);
        for (var i = 0; i < offered.Count && Table.Aspect != aspect; i++)
            Works.OrbTables.CycleAspect(_table, Block("orb_table"), offered);
        Assert.Equal(aspect, Table.Aspect);
    }

    // Units of the gas held by the glass and the table together (the orb filling and every filled orb)
    private int HeldEverywhere(ArcanaOrb gas) => Alembic.Gas.AmountOf(gas)
        + (Table.Filling.Aspect == gas.Aspect ? Table.Filling.Amount : 0)
        + Table.Filled.Count(id => OrbTableManager.FilledOrbOf(id) == gas) * OrbItem.Capacity(gas.Tier);

    [Fact]
    public void AGasPipeCarriesOnlyTheTablesAspectAndNoGasIsMadeOrLost()
    {
        var aspects = ArcanaRegistry.Catalog.All.Where(a => !a.IsFused).Take(2).ToArray();
        var (wanted, other) = (new ArcanaOrb(aspects[0], 1), new ArcanaOrb(aspects[1], 1));
        var orb = OrbItem.Capacity(1);
        Alembic.Gas.Add(wanted, orb + orb / 2);
        Alembic.Gas.Add(other, 30);
        var empty = InventoryOrbLedger.IdOf(OrbItem.Empty(1))!.Value;
        Assert.Equal(3, Works.OrbTables.TryLoad(_table, Block("orb_table"), empty, 3));
        SetTable(wanted.Aspect);
        var total = HeldEverywhere(wanted);

        for (var i = 0; i < 400; i++)
        {
            Run(ArcanaWorksConfig.GasTransferSeconds, steamed: false, step: ArcanaWorksConfig.GasTransferSeconds);
            Assert.Equal(total, HeldEverywhere(wanted));
        }

        // Every unit of its aspect reached the table: one orb filled, the next half full, the other gas untouched
        Assert.Equal(0, Alembic.Gas.AmountOf(wanted));
        Assert.Equal(30, Alembic.Gas.AmountOf(other));
        Assert.Single(Table.Filled);
        Assert.Equal(orb / 2, Table.Filling.Amount);
        Assert.Equal(1, Table.EmptyCount);
    }

    [Fact]
    public void AHalfFilledOrbTakenOffTheTableCarriesItsGasAndFillsOnWhenSetBack()
    {
        var gas = new ArcanaOrb(ArcanaRegistry.Catalog.All.First(a => !a.IsFused), 1);
        Alembic.Gas.Add(gas, 20);
        var empty = InventoryOrbLedger.IdOf(OrbItem.Empty(1))!.Value;
        Works.OrbTables.TryLoad(_table, Block("orb_table"), empty, 1);
        SetTable(gas.Aspect);
        Run(ArcanaWorksConfig.GasTransferSeconds * 10, steamed: false, step: ArcanaWorksConfig.GasTransferSeconds);
        var held = Table.Filling.Amount;
        Assert.True(held > 0);

        Assert.True(Works.OrbTables.TakeFilling(_table, out var partial, out _, out _));
        var fill = partial!.Get<OrbFillComponent>();
        Assert.Equal((gas.Aspect, held), (fill.Aspect, fill.Amount));
        Assert.Equal(1, OrbFillFrames.PartialTierOf(partial.DefinitionId));
        Assert.Equal(0, Table.FillingTier);

        Assert.True(Works.OrbTables.TryLoadPartial(_table, Block("orb_table"), 1, fill));
        Run(ArcanaWorksConfig.GasTransferSeconds * 10, steamed: false, step: ArcanaWorksConfig.GasTransferSeconds);
        Assert.Equal(20, Table.Filling.Amount);
    }

    [Fact]
    public void TheWorksSurviveASave()
    {
        var gas = ArcanaRegistry.Catalog.All.Where(a => !a.IsFused).Take(2).Select(a => new ArcanaOrb(a, 1)).ToArray();
        Alembic.Gas.Add(gas[0], 12);
        Alembic.Gas.Add(gas[1], 7);
        Works.Alembics.TryInsert(_alembic, Block("alembic"), Item("coal"), 3);
        Run(1f, steamed: true);
        var empty = InventoryOrbLedger.IdOf(OrbItem.Empty(1))!.Value;
        Works.OrbTables.TryLoad(_table, Block("orb_table"), empty, 2);
        SetTable(gas[0].Aspect);
        Run(ArcanaWorksConfig.GasTransferSeconds * 2, steamed: false, step: ArcanaWorksConfig.GasTransferSeconds);

        var json = JsonSerializer.Serialize(Works.Capture(), PlayerSaveCodec.Options);
        var restored = new ArcanaWorks();
        Assert.Equal(0, restored.Restore(JsonSerializer.Deserialize<ArcanaWorksSaveData>(json, PlayerSaveCodec.Options)));

        var alembic = restored.Alembics.StateAt(_alembic)!;
        Assert.Equal(Alembic.Gas.Layers, alembic.Gas.Layers);
        Assert.Equal((Alembic.InputId, Alembic.InputCount, Alembic.Progress),
            (alembic.InputId, alembic.InputCount, alembic.Progress));
        var table = restored.OrbTables.StateAt(_table)!;
        Assert.Equal((Table.Aspect, Table.EmptyId, Table.EmptyCount, Table.FillingTier, Table.Filling),
            (table.Aspect, table.EmptyId, table.EmptyCount, table.FillingTier, table.Filling));
    }
}
