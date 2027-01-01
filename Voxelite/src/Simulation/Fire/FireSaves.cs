using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Fire;

/// <summary>
/// The burning cells in <c>stations.json</c> (<see cref="StationSaveData.BlockFires"/>) and the world's
/// <c>/firespread</c> switch beside them, so a fire burns on where it was after a reload. A cell is kept without its
/// block: its first tick reads the block that stands there and drops the fire if that no longer burns.
/// </summary>
internal static class FireSaves
{
    /// <summary>Every cell on fire, in the save's shape.</summary>
    internal static List<StationSaveData.BlockFireData> Capture(BlockFireManager fires) => fires.Cells
        .Select(pair =>
        {
            Chunks.CellKey.Unpack(pair.Key, out var x, out var y, out var z);
            var cell = pair.Value;
            return new StationSaveData.BlockFireData
            {
                Cell = [x, y, z], Elapsed = cell.Elapsed, Duration = cell.Duration, Vigor = cell.Vigor, Tame = cell.Tame,
                Face = cell.IsSpark ? cell.Face : null,
            };
        })
        .ToList();

    /// <summary>Puts the saved cells back (at most <see cref="FireConfig.MaxCells"/>); an entry with a bad cell,
    /// clock or face is dropped. Returns how many were dropped.</summary>
    internal static int Restore(BlockFireManager fires, IReadOnlyList<StationSaveData.BlockFireData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(FireConfig.MaxCells))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key) || !float.IsFinite(data.Elapsed)
                || !float.IsFinite(data.Duration) || data.Duration <= 0f || data.Face is < 0 or > 5)
            {
                skipped++;
                continue;
            }
            fires.Restore(key.X, key.Y, key.Z, new BurningCell
            {
                Elapsed = System.Math.Clamp(data.Elapsed, 0f, data.Duration),
                Duration = data.Duration,
                Vigor = (byte)System.Math.Clamp(data.Vigor, 0, FireConfig.StartVigor),
                Tame = data.Tame,
                Face = data.Face is { } face ? (byte)face : BurningCell.NoFace,
            });
        }
        return skipped;
    }
}
