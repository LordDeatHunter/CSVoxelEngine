using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>How far a garden got, as pure rules: whatever order the rooms are done and the keys spent in, a floor can be
/// finished; its symbol gate opens for all of its rooms and no fewer; and a gate opens for what its kind asks alone.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenProgressTests
{
    private static bool IsReachable(GardenLayout layout, GardenProgress progress, GardenSpace room)
    {
        var door = layout.Links.First(l => l.B == room.Index);
        if (door.Kind != GardenGateKind.Open && !progress.HasOpened(door.Index)) return false;
        var before = layout.Spaces[door.A];
        return before.Kind != GardenSpaceKind.Room || IsReachable(layout, progress, before);
    }

    // Everything the players could do next on the floor
    private static List<Action> Choices(GardenLayout layout, GardenProgress progress, int floor)
    {
        var choices = new List<Action>();
        foreach (var room in layout.RoomsOf(floor).Where(r => IsReachable(layout, progress, r)))
        {
            if (progress.IsKeyWaiting(room.Index)) choices.Add(() => Assert.True(progress.TryTakeKey(room.Index)));
            else if (!progress.IsFinished(room.Index)) choices.Add(() => progress.FinishRoom(room.Index));
        }
        if (progress.KeysOn(floor) == 0) return choices;
        foreach (var gate in layout.Links.Where(l => l.Kind == GardenGateKind.Key && layout.Spaces[l.A].Floor == floor
                                                     && !progress.HasOpened(l.Index)))
            if (layout.Spaces[gate.A] is var before && (before.Kind != GardenSpaceKind.Room || IsReachable(layout, progress, before)))
                choices.Add(() => Assert.True(progress.TryUnlock(gate.Index)));
        return choices;
    }

    [Fact]
    public void Any_order_of_rooms_and_keys_finishes_every_floor() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var random = new Random(5);
        foreach (var site in TestGardens.MadeUp(60))
        {
            var progress = new GardenProgress(site.Layout);
            for (var floor = 1; floor <= GardenLayout.UpperFloors; floor++)
            {
                while (!progress.IsFloorFinished(floor))
                {
                    Assert.False(progress.TryOpenSymbolGate(floor), "a symbol gate opened over an unfinished floor");
                    var choices = Choices(site.Layout, progress, floor);
                    Assert.True(choices.Count > 0, $"garden {site.Hash:X} strands its players on floor {floor}");
                    choices[random.Next(choices.Count)]();
                }
                Assert.True(progress.TryOpenSymbolGate(floor));
                Assert.False(progress.TryOpenSymbolGate(floor));
            }
        }
    });

    [Fact]
    public void A_finished_room_opens_the_gates_behind_it_and_finishes_once() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var site in TestGardens.MadeUp(20))
        {
            var progress = new GardenProgress(site.Layout);
            var finished = new List<int>();
            progress.RoomFinished += finished.Add;
            foreach (var room in site.Layout.RoomsOf(1))
            {
                progress.FinishRoom(room.Index);
                progress.FinishRoom(room.Index);
                foreach (var gate in site.Layout.Links.Where(l => l.Kind != GardenGateKind.Open && l.A == room.Index))
                    Assert.Equal(gate.Kind is GardenGateKind.Puzzle or GardenGateKind.Fight, progress.HasOpened(gate.Index));
            }
            // A hub is no room to finish
            progress.FinishRoom(site.Layout.HubOf(1).Index);
            Assert.Equal(site.Layout.RoomsOf(1).Select(r => r.Index), finished);
        }
    });

    [Fact]
    public void A_hidden_key_waits_once_its_room_is_done_and_opens_only_what_it_is_spent_on() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var seen = 0;
        foreach (var site in TestGardens.MadeUp(60))
        foreach (var room in site.Layout.Spaces.Where(s => s.Purpose == GardenRoomPurpose.Falls))
        {
            var progress = new GardenProgress(site.Layout);
            Assert.False(progress.TryTakeKey(room.Index));
            progress.FinishRoom(room.Index);
            Assert.DoesNotContain(site.Layout.Links, l => progress.HasOpened(l.Index));
            Assert.True(progress.TryTakeKey(room.Index));
            Assert.True(progress.TryUnlock(site.Layout.Links.First(l =>
                l.Kind == GardenGateKind.Key && site.Layout.Spaces[l.A].Floor == room.Floor).Index));
            Assert.Equal(0, progress.KeysOn(room.Floor));
            seen++;
        }
        Assert.True(seen > 0, "no garden hides a key");
    });

    [Fact]
    public void A_key_belongs_to_its_floor_and_is_spent_on_one_gate() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var site in TestGardens.MadeUp(20))
        {
            var progress = new GardenProgress(site.Layout);
            var giver = site.Layout.RoomsOf(1).First(r => r.GivesKey);
            // One in the open waits from the start
            if (!progress.IsKeyWaiting(giver.Index)) progress.FinishRoom(giver.Index);
            Assert.True(progress.TryTakeKey(giver.Index));
            Assert.False(progress.TryTakeKey(giver.Index));
            Assert.Equal((1, 0), (progress.KeysOn(1), progress.KeysOn(2)));
            foreach (var gate in site.Layout.Links.Where(l => l.Kind == GardenGateKind.Key))
            {
                var held = progress.KeysOn(site.Layout.Spaces[gate.A].Floor);
                Assert.Equal(held > 0, progress.TryUnlock(gate.Index));
            }
            Assert.True(progress.KeysOn(1) <= 1 && progress.KeysOn(2) == 0);
        }
    });
}
