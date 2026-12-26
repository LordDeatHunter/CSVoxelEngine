using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.UI.Hud;
using Xunit;
using static VoxelEngine.Tests.Simulation.Arcana.ArcanaWorksRig;

namespace VoxelEngine.Tests.Simulation.Arcana;

/// <summary>
/// The arcana works in a live world: an alembic smelts only while steamed and releases exactly its input's aspects,
/// pauses whole when its glass has no room for the next release, and the works, an infusion under way included, survive a
/// save. The orb table's own rules are <see cref="OrbTableWorldTests"/>.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ArcanaWorksWorldTests : IDisposable
{
    private readonly ArcanaWorksRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private ArcanaWorks Works => _rig.Works;
    private AlembicState Alembic => _rig.Alembic;
    private OrbTableState Table => _rig.Table;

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
        Assert.Equal(2, Works.Alembics.TryInsert(_rig.AlembicCell, Block("alembic"), coal, 2));

        _rig.Run(ArcanaWorksConfig.SmeltSeconds * 2);
        Assert.Empty(Alembic.Gas.Layers);
        Assert.Equal(2, Alembic.InputCount);

        _rig.Run(ArcanaWorksConfig.SmeltSeconds + 0.2f, steamed: true);
        Assert.Equal(1, Alembic.InputCount);
        Assert.Equal(SourcesOf(coal, Alembic.Tier), GlassHolds());
    }

    [Fact]
    public void AGlassWithNoRoomForTheNextReleasePausesTheSmeltAndNothingIsLost()
    {
        var coal = Item("coal");
        var release = SourcesOf(coal, Alembic.Tier).Values.Sum();
        var filler = Gas(0);
        Assert.True(Alembic.Gas.Add(filler, Alembic.Gas.Capacity - release + 1));
        Works.Alembics.TryInsert(_rig.AlembicCell, Block("alembic"), coal, 1);
        var before = Alembic.Gas.Total;

        _rig.Run(ArcanaWorksConfig.SmeltSeconds * 3, steamed: true);

        Assert.True(Alembic.Full);
        Assert.Equal(1, Alembic.InputCount);
        Assert.Equal(before, Alembic.Gas.Total);

        // Room made: the paused smelt finishes and releases all of it
        Alembic.Gas.Take(filler, 1);
        _rig.Run(ArcanaWorksConfig.SmeltSeconds + 0.2f, steamed: true);
        Assert.Equal(0, Alembic.InputCount);
        Assert.False(Alembic.Full);
        Assert.Equal(Alembic.Gas.Capacity, Alembic.Gas.Total);
    }

    [Fact]
    public void TheLookAtLabelShowsAGasInManyLayersOnceWithAllItsUnits()
    {
        for (var i = 0; i < 3; i++)
        {
            Alembic.Gas.Add(Gas(0), 4);
            Alembic.Gas.Add(Gas(1), 7);
        }
        Assert.True(Alembic.Gas.Layers.Count > 2);

        var bars = ArcanaWorksReadout.Bars(Works, _rig.World.Manager, Block("alembic"), _rig.AlembicCell)!;

        // The gas lying highest leads
        Assert.Equal(new[] { Gas(1), Gas(0) }.Select(g => $"{g.Aspect.Name} {Alembic.Gas.AmountOf(g)}"), bars.Select(b => b.Label));
        Assert.Equal(Alembic.Gas.Total / (float)Alembic.Gas.Capacity, bars.Sum(b => b.Fraction), 4);
    }

    [Fact]
    public void TheWorksSurviveASave()
    {
        var gas = Gas(0);
        Alembic.Gas.Add(gas, 12);
        Alembic.Gas.Add(Gas(1), 7);
        Works.Alembics.TryInsert(_rig.AlembicCell, Block("alembic"), Item("coal"), 3);
        _rig.Run(1f, steamed: true);
        _rig.Load(2, gas.Aspect);
        Assert.True(_rig.Infuse());
        _rig.Run(ArcanaWorksConfig.GasTransferSeconds, step: ArcanaWorksConfig.GasTransferSeconds);
        Assert.True(Table.Infusing);

        var json = JsonSerializer.Serialize(Works.Capture(), PlayerSaveCodec.Options);
        var restored = new ArcanaWorks();
        Assert.Equal(0, restored.Restore(JsonSerializer.Deserialize<ArcanaWorksSaveData>(json, PlayerSaveCodec.Options)));

        var alembic = restored.Alembics.StateAt(_rig.AlembicCell)!;
        Assert.Equal(Alembic.Gas.Layers, alembic.Gas.Layers);
        Assert.Equal((Alembic.InputId, Alembic.InputCount, Alembic.Progress),
            (alembic.InputId, alembic.InputCount, alembic.Progress));
        var table = restored.OrbTables.StateAt(_rig.TableCell)!;
        Assert.Equal((Table.Aspect, Table.EmptyId, Table.EmptyCount, Table.FillingTier, Table.Filling, Table.Infusing),
            (table.Aspect, table.EmptyId, table.EmptyCount, table.FillingTier, table.Filling, table.Infusing));
    }
}
