using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Items;

namespace VoxelEngine.Interaction;

/// <summary>
/// The scythe's area harvest: when a scythe's swing lands (<see cref="ReapSwing"/>), every block of the held
/// item's sweep tag (<see cref="SweepProfile"/>, grass, ferns, shrubs and webs) within the sweep's radius in columns of
/// the swing's center and one cell up or down breaks, each through the full break path (drops, support pops, fluid and
/// every other hook), nearest first. A scythe breaks nothing else and nothing any other way. Only the authoritative
/// world reaps (singleplayer and the server); a client gets the cells from the server. GL-free rules;
/// <see cref="Interaction.Players.PlayerActions.ReapFor"/> runs them.
/// </summary>
public static class ScytheSweep
{
    /// <summary>The widest sweep an item may name.</summary>
    public const int MaxRadius = 4;

    /// <summary>
    /// The cell a swing's harvest is centered on: the block under the crosshair (<paramref name="aimed"/>) when the
    /// aim rests on one, else the cell <see cref="ScytheConfig.ReapAheadBlocks"/> ahead of the feet along the look's
    /// level heading, at the feet's own height (<paramref name="eye"/>, <paramref name="forward"/> are the swinger's).
    /// </summary>
    public static Vector3 Center(Vector3? aimed, Vector3 eye, Vector3 forward)
    {
        if (aimed is { } cell) return cell;
        var flat = new Vector3(forward.X, 0f, forward.Z);
        flat = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.Zero;
        var ahead = eye - new Vector3(0f, Player.Camera.EyeHeight, 0f) + flat * ScytheConfig.ReapAheadBlocks;
        return new Vector3(System.MathF.Floor(ahead.X), System.MathF.Floor(ahead.Y + 0.5f), System.MathF.Floor(ahead.Z));
    }

    /// <summary>The cells a sweep of <paramref name="radius"/> round <paramref name="center"/> reaches, the center
    /// among them, nearest first (horizontally, then by height).</summary>
    public static List<Vector3> Cells(Vector3 center, int radius)
    {
        var cells = new List<Vector3>();
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
            cells.Add(center + new Vector3(dx, dy, dz));
        cells.Sort((a, b) =>
        {
            var da = Vector2.DistanceSquared(new Vector2(a.X, a.Z), new Vector2(center.X, center.Z));
            var db = Vector2.DistanceSquared(new Vector2(b.X, b.Z), new Vector2(center.X, center.Z));
            return da != db ? da.CompareTo(db) : System.Math.Abs(a.Y - center.Y).CompareTo(System.Math.Abs(b.Y - center.Y));
        });
        return cells;
    }
}
