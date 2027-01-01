using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>A Lost Garden on the strip: the floor of all with its rooms, the keys on the shared ring and the gate over the
/// way down; on the lowest floor its boss.</summary>
internal sealed class GardenReader(GardenManager gardens, Func<IReadOnlyList<GardenBoss>> bosses) : IDungeonReader
{
    // The upper floors and the boss's under them
    private const int Floors = GardenLayout.UpperFloors + 1;

    public DungeonReadout? Read(Vector3 eye, DungeonReadout? last)
    {
        if (gardens.FindIndoors(eye) is not { } record) return null;
        if (record.Conquered && last?.Theme != DungeonThemeKeys.Garden) return null;
        var (x, y, z) = eye.BlockCell();
        return Of(record, record.Site.SpaceAt(x, y, z)?.Floor ?? FloorAt(record.Site.Layout, y), bosses());
    }

    /// <summary>The readout of <paramref name="record"/> on <paramref name="floor"/> (from 1, the top one).</summary>
    internal static DungeonReadout Of(GardenRecord record, int floor, IReadOnlyList<GardenBoss> bosses)
    {
        var place = DungeonReadout.FloorName(floor, Floors);
        if (floor > GardenLayout.UpperFloors)
            return new DungeonReadout(DungeonThemeKeys.Garden, place, Boss: BossOf(record, bosses));
        var (finished, total) = record.Progress.RoomsOn(floor);
        var gate = record.Site.Layout.SymbolGateOf(floor);
        return new DungeonReadout(DungeonThemeKeys.Garden, place,
            DungeonRow.WithLeft(DungeonPiece.Room, total - finished, total),
            Door: record.Progress.HasOpened(gate.Index) ? DungeonDoor.Open : DungeonDoor.Locked,
            Keys: record.Progress.KeysOn(floor));
    }

    /// <summary>The floor of row <paramref name="y"/> where no space holds the cell (a doorway, a puzzle's pit): that of the
    /// spaces whose ceiling is the next one up.</summary>
    internal static int FloorAt(GardenLayout layout, int y)
    {
        GardenSpace? over = null;
        foreach (var space in layout.Spaces)
            if (space.Kind != GardenSpaceKind.Stair && space.CeilingY >= y && (over == null || space.CeilingY < over.CeilingY))
                over = space;
        return over?.Floor ?? 1;
    }

    private static DungeonBoss BossOf(GardenRecord record, IReadOnlyList<GardenBoss> bosses)
    {
        if (record.Conquered) return DungeonBoss.Slain;
        var hall = GardenHalls.ArenaOf(record.Site);
        foreach (var boss in bosses)
            if (!boss.IsDying && !boss.IsDead && boss.Arena is { } own && hall.Contains(own.Floor))
                return boss.Dormant ? DungeonBoss.Sleeping : DungeonBoss.Awake;
        return DungeonBoss.None;
    }
}
