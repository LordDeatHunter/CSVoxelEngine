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
