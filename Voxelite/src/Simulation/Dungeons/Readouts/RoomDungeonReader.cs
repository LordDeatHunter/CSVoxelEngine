using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Content.Structures;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Structures.Dungeons;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>A buried room-set dungeon (<c>data/dungeons</c>) on the strip, for every kind with a <c>banner</c>: the floor,
/// counted from the top as a body comes down, its sleepers or egg sacs and its chests. Its shaft or tunnel is still
/// outside. <paramref name="sitesKnown"/> is whether the dungeons around an eye have been judged yet
/// (<see cref="SiteWarmup"/>).</summary>
internal sealed class RoomDungeonReader(DungeonCells cells, Func<Vector3, bool> sitesKnown) : IDungeonReader
{
    // Sites whose contents are remembered before the memo starts over
    private const int MemoCapacity = 64;

    private readonly Dictionary<(int Kind, int X, int Z), FloorContents[]> _contents = [];

    /// <summary>What generation put on one floor.</summary>
    private sealed class FloorContents
    {
        public readonly List<(int X, int Y, int Z)> Beds = [];
        public readonly List<(int X, int Y, int Z)> Sacs = [];
        public readonly List<(int X, int Y, int Z)> Chests = [];
    }

    public DungeonReadout? Read(Vector3 eye, DungeonReadout? last)
    {
        // Judging a cold site here would hold the game up for as long as a second: the strip stays as it is until then
        if (!sitesKnown(eye)) return IsRoomDungeon(last?.Theme) ? last : null;
        var (x, y, z) = (eye - new Vector3(0f, Camera.EyeHeight, 0f)).BlockCell();
        foreach (var site in DungeonPlacement.SitesNear(x, z, 0))
        {
            if (site.Spec.Banner == null || FloorAt(site, x, y, z) is not { } floor) continue;
            var contents = ContentsOf(site);
            var (main, chests) = RowsOf(contents[floor]);
            if (last?.Theme != site.Spec.Name && IsCleared(contents)) return null;
            return new DungeonReadout(site.Spec.Name, DungeonReadout.FloorName(contents.Length - floor, contents.Length),
                main, chests);
        }
        return null;
    }

    private static bool IsRoomDungeon(string? theme)
    {
        foreach (var spec in DungeonRegistry.All)
            if (spec.Name == theme) return true;
        return false;
    }

    /// <summary>The layout floor (0 the lowest) whose room holds feet in a cell, or null outside every room.</summary>
    internal static int? FloorAt(DungeonSite site, int x, int y, int z)
    {
        var row = y - site.FloorY;
        if (row < 0 || y >= site.CeilingY) return null;
        var floor = row / (site.Layout.FloorHeight - 1);
        return site.Layout.RoomAt(floor, x - site.CenterX, z - site.CenterZ) != null ? floor : null;
    }

    private (DungeonRow Main, DungeonRow Chests) RowsOf(FloorContents floor) =>
        (floor.Beds.Count > 0 ? cells.BedRow(floor.Beds) : cells.SacRow(floor.Sacs), cells.ChestRow(floor.Chests));

    private bool IsCleared(FloorContents[] contents)
    {
        foreach (var floor in contents)
        {
            var (main, chests) = RowsOf(floor);
            if (!main.IsCleared || !chests.IsCleared) return false;
        }
        return true;
    }

    // A pure scan of the layout, like the sleeper beds' own (SleeperCells)
    private FloorContents[] ContentsOf(DungeonSite site)
    {
        var key = (site.Spec.Index, site.CenterX, site.CenterZ);
        if (_contents.TryGetValue(key, out var contents)) return contents;
        if (_contents.Count >= MemoCapacity) _contents.Clear();
        var layout = site.Layout;
        contents = new FloorContents[layout.Floors];
        for (var floor = 0; floor < contents.Length; floor++) contents[floor] = new FloorContents();
        foreach (var room in layout.Rooms)
        {
            var floorRow = layout.FloorRow(room.Floor);
            for (var lx = room.X + 1; lx < room.MaxX; lx++)
            for (var lz = room.Z + 1; lz < room.MaxZ; lz++)
            for (var row = floorRow + 1; row < floorRow + layout.FloorHeight - 1; row++)
            {
                var cell = layout.CellAt(lx, row, lz);
                if (cell <= 0 || BlockType.ById[StructureCell.BlockOf(cell)] is not { } block) continue;
                var into = block.SleeperEntity != null ? contents[room.Floor].Beds
                    : block.Hatch != null ? contents[room.Floor].Sacs
                    : block.Chest is { HasLoot: true } ? contents[room.Floor].Chests
                    : null;
                into?.Add((site.CenterX + lx, site.FloorY + row, site.CenterZ + lz));
            }
        }
        return _contents[key] = contents;
    }
}
