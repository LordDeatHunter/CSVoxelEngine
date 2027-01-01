using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Chambers;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// The chamber caves as a cave lava lake's search sees them (<see cref="Features.Underground.CaveLavaLakes"/>): the floor
/// centers of the rooms whose floors lie in a box (each dome's, a lower room's included), which the search tries before
/// its hashed columns so a lower room or a bowl in a room finds its lake, and whether a cell lies on a chamber's passage,
/// where a lake would close the way from one room to the next. Read from the sites alone (a pure function of the box and
/// the seed), so every chunk a lake crosses plans the same lake; empty in a world without chambers.
/// </summary>
internal sealed class ChamberFloors
{
    private readonly List<ChamberSite> _sites = [];

    /// <summary>The chambers reaching the box from (x0, y0, z0) to (x1, y1, z1), inclusive.</summary>
    public ChamberFloors(int x0, int y0, int z0, int x1, int y1, int z1)
    {
        if (ChamberCaves.Active) ChamberSites.Gather(new ChamberBox(x0, y0, z0, x1, y1, z1), _sites);
    }

    /// <summary>Adds the floor center of every room whose center and floor lie in the box to <paramref name="into"/>,
    /// the lowest floor first.</summary>
    public void Centers(int x0, int y0, int z0, int x1, int y1, int z1, List<(int X, int Z)> into)
    {
        var found = new List<(float Floor, int X, int Z)>();
        foreach (var site in _sites)
        foreach (var dome in site.Domes)
        {
            var x = (int)MathF.Floor(dome.X);
            var z = (int)MathF.Floor(dome.Z);
            if (x < x0 || x > x1 || z < z0 || z > z1 || dome.FloorY < y0 || dome.FloorY > y1) continue;
            found.Add((dome.FloorY, x, z));
        }
        found.Sort();
        foreach (var (_, x, z) in found) into.Add((x, z));
    }

    /// <summary>Whether the cell lies on (or within the warp's reach of) a chamber passage's bore.</summary>
    public bool OnPassage(int x, int y, int z)
    {
        foreach (var site in _sites)
        foreach (var passage in site.Passages)
        {
            if (!passage.Bounds.Contains(x, y, z)) continue;
            if (passage.Distance(x + 0.5f, y + 0.5f, z + 0.5f, out _) < ChamberConfig.WarpAcross) return true;
        }
        return false;
    }
}
