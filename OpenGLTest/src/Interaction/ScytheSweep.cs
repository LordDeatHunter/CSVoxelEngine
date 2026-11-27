using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Items;

namespace VoxelEngine.Interaction;

/// <summary>
/// The scythe's area harvest: when a block of the held item's sweep tag (<see cref="SweepProfile"/>, grass and ferns)
/// breaks, every other block of that tag within the sweep's radius in columns and one cell up or down breaks too, each
/// through the full break path (drops, support pops, fluid and every other hook), nearest first. Only the authoritative
/// world sweeps (singleplayer and the server); a client predicts its own cell and gets the rest from the server's cell
/// changes. GL-free rules; <see cref="World.SweepAfterBreak"/> runs them.
/// </summary>
public static class ScytheSweep
{
    /// <summary>The widest sweep an item may name.</summary>
    public const int MaxRadius = 4;

    /// <summary>Whether breaking <paramref name="brokenId"/> with <paramref name="held"/> sweeps: the item has a sweep
    /// and the broken block carries its tag.</summary>
    public static bool Sweeps(Item? held, ushort brokenId) =>
        held?.Sweep is { } sweep && brokenId != 0 && ContentRegistry.IsInTag(sweep.Tag, brokenId);

    /// <summary>The cells around <paramref name="center"/> a sweep of <paramref name="radius"/> reaches, the center left
    /// out, nearest first (horizontally, then by height).</summary>
    public static List<Vector3> Cells(Vector3 center, int radius)
    {
        var cells = new List<Vector3>();
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
        {
            if (dx == 0 && dy == 0 && dz == 0) continue;
            cells.Add(center + new Vector3(dx, dy, dz));
        }
        cells.Sort((a, b) =>
        {
            var da = Vector2.DistanceSquared(new Vector2(a.X, a.Z), new Vector2(center.X, center.Z));
            var db = Vector2.DistanceSquared(new Vector2(b.X, b.Z), new Vector2(center.X, center.Z));
            return da != db ? da.CompareTo(db) : System.Math.Abs(a.Y - center.Y).CompareTo(System.Math.Abs(b.Y - center.Y));
        });
        return cells;
    }
}
