using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.WorldGen.Dens;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>A spider den on the strip: its egg sacs, the chest at its heart and the broodmother, once she stands.</summary>
internal sealed class DenReader(SpiderDenManager dens, DungeonCells cells, Func<double> now) : IDungeonReader
{
    // The den read last: a player stays in one for a while, and its sacs are a scan of its whole floor
    private ((int X, int Z) Den, List<(int X, int Y, int Z)> Sacs)? _sacs;

    public DungeonReadout? Read(Vector3 eye, DungeonReadout? last)
    {
        if (!SpiderDenSites.TryFindAt(eye, out var den)) return null;
        var sacs = cells.SacRow(SacsOf(den));
        var chest = cells.ChestRow([den.Heart]);
        var boss = dens.HasBroodmother(den) ? DungeonBoss.Awake
            : dens.IsBroodmotherSlain(den, now()) ? DungeonBoss.Slain
            : DungeonBoss.None;
        if (boss == DungeonBoss.Slain && sacs.IsCleared && chest.IsCleared && last?.Theme != DungeonThemeKeys.Den) return null;
        return new DungeonReadout(DungeonThemeKeys.Den, "", sacs, chest, Boss: boss);
    }

    private List<(int X, int Y, int Z)> SacsOf(DenSite den)
    {
        var key = (den.CellX, den.CellZ);
        if (_sacs is { } known && known.Den == key) return known.Sacs;
        var sacs = SpiderDenStamp.EggSacCells(den);
        _sacs = (key, sacs);
        return sacs;
    }
}
