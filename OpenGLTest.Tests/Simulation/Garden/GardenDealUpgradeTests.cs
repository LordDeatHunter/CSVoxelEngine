using System;
using System.Linq;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>
/// A save whose gardens were dealt other rooms, gates and keys: a floor somebody had begun, or with a saved chunk on its
/// rooms, stands open to its end, every other one is as new, and a save of the present deal is left alone.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenDealUpgradeTests
{
    private static StationSaveData Old(params StationSaveData.GardenData[] gardens) => new() { Gardens = [.. gardens] };

    private static StationSaveData.GardenData Begun(GardenSite site, int[]? rooms = null, int[]? keys = null, int[]? gates = null) =>
        new() { Cell = [site.CellX, site.CellZ, site.Set], Unconquered = true, Rooms = rooms, Keys = keys, Gates = gates };

    private static GardenRecord Load(GardenSite site, StationSaveData saved)
    {
        var writer = new TowerBlockWriter(new ChunkManager(null!), new FluidManager(), new LeafDecayManager(),
            new FallingBlockManager(), null);
        var gardens = new GardenManager(writer);
        Assert.Equal(0, gardens.Restore(saved.Gardens));
        return gardens.Track(site);
    }

    private static void AssertOpen(GardenRecord record, int floor)
    {
        var layout = record.Site.Layout;
        Assert.True(record.Progress.IsFloorFinished(floor));
        Assert.All(layout.Links.Where(l => l.Kind != GardenGateKind.Open && layout.Spaces[l.A].Floor == floor),
            gate => Assert.True(record.Progress.HasOpened(gate.Index), $"a {gate.Kind} gate of floor {floor} is still shut"));
        Assert.All(layout.RoomsOf(floor), room => Assert.False(record.Progress.IsKeyWaiting(room.Index)));
        Assert.Equal(0, record.Progress.KeysOn(floor));
    }

    [Fact]
    public void Whatever_was_done_on_a_floor_opens_it_and_leaves_the_next_as_new() => TestGardens.WithFirst(site =>
    {
        var room = site.Layout.RoomsOf(1).First().Index;
        var giver = site.Layout.RoomsOf(1).First(r => r.GivesKey).Index;
        var gate = site.Layout.Links.First(l => l.Kind == GardenGateKind.Key && site.Layout.Spaces[l.A].Floor == 1).Index;
        foreach (var begun in new[] { Begun(site, rooms: [room]), Begun(site, keys: [giver]), Begun(site, gates: [gate]) })
        {
            var saved = Old(begun);
            GardenDealUpgrade.Apply(saved, []);
            var record = Load(site, saved);
            Assert.False(record.Conquered);
            AssertOpen(record, 1);
            Assert.False(record.Progress.IsStartedOn(2));
        }
    });

    [Fact]
    public void A_saved_chunk_on_its_rooms_opens_a_floor_nobody_had_begun() => TestGardens.WithFirst(site =>
    {
        for (var floor = 1; floor <= GardenLayout.UpperFloors; floor++)
        {
            var room = site.Layout.RoomsOf(floor).First();
            var (x, z) = site.ToWorld(room.Box.CenterU, room.Box.CenterV);
            var saved = new StationSaveData();
            GardenDealUpgrade.Apply(saved, [ChunkKey.PackBlock(x, room.FloorY + 1, z)]);
            AssertOpen(Load(site, saved), floor);
        }

        // One over the hill is none of the garden's
        var elsewhere = new StationSaveData();
        GardenDealUpgrade.Apply(elsewhere, [ChunkKey.PackBlock(site.CenterX, site.TopY + 4 * Chunk.Size, site.CenterZ)]);
        Assert.Null(elsewhere.Gardens);
    });

    [Fact]
    public void An_old_gate_is_swept_out_of_every_doorway_of_an_opened_floor() => TestGardens.WithFirst(site =>
    {
        var saved = Old(Begun(site, rooms: [site.Layout.RoomsOf(1).First().Index]));
        GardenDealUpgrade.Apply(saved, []);
        var record = Load(site, saved);
        foreach (var link in site.Layout.Links.Where(l => site.Layout.Spaces[l.A].Floor == 1))
        foreach (var kind in Enum.GetValues<GardenGateKind>())
        {
            var old = link with { Kind = kind };
            foreach (var (u, y, v) in old.GateCells)
            {
                var (x, z) = site.ToWorld(u, v);
                Assert.Contains((x, y, z, GardenPalette.GateBlock(old, u, y, v)), record.GatesLeft);
            }
        }
    });

    [Fact]
    public void A_conquered_garden_and_a_save_of_the_present_deal_stay_as_they_are() => TestGardens.WithFirst(site =>
    {
        var room = site.Layout.RoomsOf(1).First();
        var (x, z) = site.ToWorld(room.Box.CenterU, room.Box.CenterV);
        long[] chunks = [ChunkKey.PackBlock(x, room.FloorY + 1, z)];

        var conquered = Old(new StationSaveData.GardenData { Cell = [site.CellX, site.CellZ, site.Set] });
        GardenDealUpgrade.Apply(conquered, chunks);
        Assert.True(Load(site, conquered).Conquered);
        Assert.Single(conquered.Gardens!);

        // Upgraded once, a save is never upgraded again, on disk either
        var saved = Old(Begun(site, rooms: [room.Index]));
        saved.GardenDeal = GardenDealUpgrade.Version;
        var reread = StationSaveCodec.TryParse(StationSaveCodec.ToBytes(saved))!;
        GardenDealUpgrade.Apply(reread, chunks);
        Assert.Equal(room.Index, Assert.Single(Assert.Single(reread.Gardens!).Rooms!));
    });

    [Fact]
    public void An_entry_naming_no_garden_is_left_for_the_restore_to_skip() => TestGardens.WithFirst(site =>
    {
        var saved = Old(new StationSaveData.GardenData { Cell = [site.CellX, site.CellZ, 7], Unconquered = true },
            new StationSaveData.GardenData { Unconquered = true });
        GardenDealUpgrade.Apply(saved, []);
        Assert.Equal(2, saved.Gardens!.Count);
    });
}
