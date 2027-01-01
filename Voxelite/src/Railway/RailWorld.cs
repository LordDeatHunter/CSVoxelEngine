using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Railway.Carts;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Railway;

/// <summary>
/// What a world's chunks and power networks tell its carts (<see cref="ICartWorld"/>): a cart waits while the chunk
/// under it is not loaded; a track drive (a block whose <c>power.machine</c> is <c>drive</c>) within
/// <see cref="RailConfig.DriveReachBlocks"/> of it pushes it the way the drive's arrow points (its facing's back, the
/// way its placer looked) while the drive's network turns, faster the faster it turns, and brakes it while it stands
/// still; a buffer stop (<c>railBuffer</c>) at the end of track throws it back. Both sides ask the same cells, a client
/// its mirrored ones with the server's network speeds, so a cart drives alike on both. Main thread only.
/// </summary>
internal sealed class RailWorld(ChunkManager chunks, PowerManager power) : ICartWorld
{
    public bool IsLoaded(Vector3 point)
    {
        var (x, y, z) = point.BlockCell();
        return chunks.ChunkAt(x, y, z) != null;
    }

    public CartDrive DriveAt(Vector3 point, Vector3 along)
    {
        var (px, py, pz) = (point + new Vector3(0f, TrackGraph.BodyLift, 0f)).BlockCell();
        for (var dy = -1; dy <= 0; dy++)
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            int x = px + dx, y = py + dy, z = pz + dz;
            if (!chunks.TryGetCell(x, y, z, out var id, out var state)) continue;
            if (BlockType.ById[id]?.Power is not { Machine: MachineKind.Drive }) continue;
            var center = new Vector3(x + 0.5f, point.Y, z + 0.5f);
            if (Vector3.Distance(center, point) > RailConfig.DriveReachBlocks) continue;
            var speed = power.SpeedAt((x, y, z));
            if (speed <= 0f) return new CartDrive(true, false, 0f, 0);
            var arrow = PushDirection(state);
            var lined = Vector3.Dot(arrow, along.FlattenY().NormalizeSafeOr(Vector3.Zero));
            var way = MathF.Abs(lined) < 0.3f ? 0 : MathF.Sign(lined);
            return new CartDrive(true, true, RailConfig.DriveSpeed * Math.Clamp(speed, 0.5f, 2f), way);
        }
        return CartDrive.None;
    }

    public bool IsBufferAt(Vector3 end)
    {
        var (px, py, pz) = (end + new Vector3(0f, TrackGraph.BodyLift, 0f)).BlockCell();
        for (var dy = -1; dy <= 0; dy++)
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (!chunks.TryGetCell(px + dx, py + dy, pz + dz, out var id, out _)) continue;
            if (BlockType.ById[id]?.RailBuffer != true) continue;
            var center = new Vector3(px + dx + 0.5f, end.Y, pz + dz + 0.5f);
            if (Vector3.Distance(center, end) <= 1.3f) return true;
        }
        return false;
    }

    /// <summary>The way a drive in cell state <paramref name="state"/> pushes: its model's south, turned by its facing
    /// (the back of the front its placer faced, so the way the placer looked).</summary>
    public static Vector3 PushDirection(byte state) => HorizontalFacing.RotateDirection(Vector3.UnitZ, state & 3);
}
