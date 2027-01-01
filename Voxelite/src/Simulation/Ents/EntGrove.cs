using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen.Ents;

namespace VoxelEngine.Simulation.Ents;

/// <summary>
/// The living side of the forest ents' sites (<see cref="EntSites"/>), authoritative worlds only (singleplayer and a
/// server; a client mirrors the ents it is sent). Every <see cref="ForestEntConfig.RaiseCheckSeconds"/> it stands an ent
/// asleep on each site within <see cref="ForestEntConfig.RaiseBlocks"/> of a player that has none, far enough out that
/// nobody sees a tree appear, a flying or creative player's too: they look for one like anybody. A slain one is remembered
/// by its cell and saved with the stations (<see cref="Capture"/>): its site stays empty for good.
/// </summary>
public sealed class EntGrove
{
    private readonly ForestEntManager _ents;
    private readonly Func<int, int, EntSite?> _siteOf;
    private readonly HashSet<(int X, int Z)> _slain = [];
    private float _sinceCheck = ForestEntConfig.RaiseCheckSeconds;

    /// <summary>Raises ents in <paramref name="ents"/>; <paramref name="siteOf"/> gives a cell's site (worldgen's
    /// <see cref="EntSites.TryGetSite"/> by default).</summary>
    internal EntGrove(ForestEntManager ents, Func<int, int, EntSite?>? siteOf = null)
    {
        _ents = ents;
        _siteOf = siteOf ?? (static (x, z) => EntSites.TryGetSite(x, z, out var site) ? site : null);
        ents.Defeated += Remember;
    }

    /// <summary>Whether the ent of site cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) was slain.</summary>
    public bool IsSlain(int cellX, int cellZ) => _slain.Contains((cellX, cellZ));

    private void Remember(ForestEnt ent)
    {
        if (ent.Cell is { } cell) _slain.Add(cell);
    }

    /// <summary>Raises what is missing near each of <paramref name="targets"/>, on ground that is loaded.</summary>
    internal void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _sinceCheck += deltaTime;
        if (_sinceCheck < ForestEntConfig.RaiseCheckSeconds) return;
        _sinceCheck = 0f;

        const float reach = ForestEntConfig.RaiseBlocks;
        for (var t = 0; t < targets.Count; t++)
        {
            var eye = targets[t].Eye;
            var maxX = EntSites.CellOf(MathUtils.FloorToInt(eye.X + reach));
            var maxZ = EntSites.CellOf(MathUtils.FloorToInt(eye.Z + reach));
            for (var cellX = EntSites.CellOf(MathUtils.FloorToInt(eye.X - reach)); cellX <= maxX; cellX++)
            for (var cellZ = EntSites.CellOf(MathUtils.FloorToInt(eye.Z - reach)); cellZ <= maxZ; cellZ++)
                if (!IsSlain(cellX, cellZ) && _siteOf(cellX, cellZ) is { } site
                    && Vector3.DistanceSquared(eye, site.Feet) <= reach * reach)
                    Raise(site, chunks);
        }
    }

    private void Raise(EntSite site, ChunkManager chunks)
    {
        foreach (var ent in _ents.Mobs)
            if (ent.Cell == (site.CellX, site.CellZ)) return;
        // Its ground must be loaded, and still be ground: an imported map or a digger may have taken it away
        if (!chunks.TryGetCell(site.X, site.Ground, site.Z, out var ground, out _) || !BlockType.IsSolid(ground)) return;
        // ... with room for the trunk: none grows through what somebody built there
        for (var above = 1; above <= ForestEntConfig.Height; above++)
            if (!chunks.TryGetCell(site.X, site.Ground + above, site.Z, out var id, out _) || BlockType.IsSolid(id)) return;
        if (_ents.Raise(site.Feet, site.Yaw) is { } raised) raised.Cell = (site.CellX, site.CellZ);
    }

    /// <summary>The slain ents, for <c>stations.json</c>; null when there are none.</summary>
    internal List<StationSaveData.EntData>? Capture()
    {
        if (_slain.Count == 0) return null;
        var saved = new List<StationSaveData.EntData>(_slain.Count);
        foreach (var (x, z) in _slain) saved.Add(new StationSaveData.EntData { Cell = [x, z] });
        return saved;
    }

    /// <summary>Puts back the slain ones <see cref="Capture"/> saved; a malformed entry is skipped.</summary>
    internal void Restore(List<StationSaveData.EntData>? saved)
    {
        _slain.Clear();
        if (saved == null) return;
        foreach (var ent in saved)
            if (ent.Cell is { Length: 2 } cell) _slain.Add((cell[0], cell[1]));
    }
}
