using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Entities;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Simulation.Tower;

/// <summary>
/// The end of the defeated towers' domes, on the authoritative side: once a tower's king has finished dying, its altar
/// strikes the forcefield and the dome dissolves, on the clock <see cref="TowerRecord.DomeSeconds"/> alone. Every living
/// player at the tower is taken to watch it from outside (<see cref="TowerSceneShots"/>, on the world's
/// <see cref="SceneStage"/>); it runs the same with nobody there, after everybody skipped and after a reload, which goes on
/// where it was without a camera. A block of the dome is taken away once its film has dissolved
/// (<see cref="ForcefieldDissolve.IsCellGone"/>); one in an unloaded chunk is left to the collapse, which waits for such
/// chunks. The clock runs on past the scene while the tower trembles, and the collapse starts at its end
/// (<see cref="TowerRecord.IsDueToFall"/>). Main thread only.
/// </summary>
internal sealed class TowerDomeFalls(SceneStage? stage)
{
    // The dome's blocks still standing, the nearest to the hit last
    private readonly Dictionary<TowerRecord, List<(int X, int Y, int Z, float Distance)>> _standing = [];

    internal void Update(float deltaTime, TowerRecord record, TowerBlockWriter blocks, ChunkManager chunks,
        IReadOnlyList<IMobTarget> targets)
    {
        if (record.Site is not { } site || !record.BossDefeated || record.IsKingDying) return;
        if (record.DomeSeconds is not { } seconds)
        {
            record.DomeSeconds = 0f;
            stage?.Play(TowerSceneShots.Of(record, chunks), targets, target => IsAtTower(record, target.Eye));
            Log.WriteLine($"Tower at ({record.CenterX}, {record.CenterZ}) turns its altar on its forcefield.");
            return;
        }
        record.DomeSeconds = MathF.Min(seconds + deltaTime, TowerSceneConfig.EndSeconds);
        if (!record.IsDomeGone || _standing.ContainsKey(record)) TakeAway(record, site, blocks);
    }

    /// <summary>Whether a player whose eye is at <paramref name="eye"/> is in, on or close round the tower: not one in a cave
    /// far below it.</summary>
    internal static bool IsAtTower(TowerRecord record, Vector3 eye) =>
        TowerRules.PlayerNear(eye, record.CenterX, record.CenterZ, record.OuterRadius)
        && eye.Y >= record.Floors[0].BottomY - TowerSceneConfig.ViewerBelowBlocks;

    private void TakeAway(TowerRecord record, TowerSite site, TowerBlockWriter blocks)
    {
        var shape = TowerDomeShape.Of(record);
        if (!_standing.TryGetValue(record, out var cells)) _standing[record] = cells = CellsOf(site, shape.Hit);

        var sinceHit = record.DomeSeconds!.Value - TowerSceneConfig.HitSeconds;
        while (cells.Count > 0 && ForcefieldDissolve.IsCellGone(cells[^1].Distance, shape.Reach, sinceHit))
        {
            var (x, y, z, _) = cells[^1];
            if (blocks.TryClear(x, y, z, TowerPalette.ForcefieldBlock) == TowerWriteResult.Capped) return;
            cells.RemoveAt(cells.Count - 1);
        }
        if (cells.Count == 0 && record.IsDomeGone) _standing.Remove(record);
    }

    private static List<(int X, int Y, int Z, float Distance)> CellsOf(TowerSite site, Vector3 hit)
    {
        var cells = new List<(int X, int Y, int Z, float Distance)>();
        for (var y = TowerDome.BaseY(site); y <= TowerDome.TopY(site); y++)
        for (var dx = -site.Radius; dx <= site.Radius; dx++)
        for (var dz = -site.Radius; dz <= site.Radius; dz++)
        {
            if (!TowerDome.Holds(site, dx, y, dz)) continue;
            var (x, z) = (site.CenterX + dx, site.CenterZ + dz);
            cells.Add((x, y, z, Vector3.Distance(hit, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f))));
        }
        cells.Sort((a, b) => b.Distance.CompareTo(a.Distance));
        return cells;
    }
}
