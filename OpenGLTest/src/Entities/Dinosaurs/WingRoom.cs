using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>
/// Whether there is room for a pair of wide wings, GL-free: what a <see cref="Pterodactyl"/> asks before it flies a circle or
/// starts a dive, since its body box is far narrower than its span.
/// </summary>
internal static class WingRoom
{
    // How far apart the places along a way are looked at
    private const float StepBlocks = 1.5f;

    /// <summary>Whether a flat box of <paramref name="halfSpan"/> and half a block up and down meets nothing solid all the
    /// way from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static bool Clear(ChunkManager chunks, Vector3 from, Vector3 to, float halfSpan)
    {
        var steps = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(from, to) / StepBlocks));
        for (var i = 0; i <= steps; i++)
            if (!ClearAt(chunks, Vector3.Lerp(from, to, i / (float)steps), halfSpan)) return false;
        return true;
    }

    /// <summary>Whether the same box is clear at <paramref name="at"/>.</summary>
    public static bool ClearAt(ChunkManager chunks, Vector3 at, float halfSpan) =>
        !BoxSweep.IsColliding(at, new Vector3(halfSpan, 0.5f, halfSpan), chunks);

    /// <summary>
    /// A circle round the column of <paramref name="center"/> (its height says where to look from) with room for the wings all
    /// along it: as high over the floor as <paramref name="height"/> and the ceiling allow. Null when the column is rock, the
    /// hall too low or something stands in the ring.
    /// </summary>
    public static WingCircle? CircleAt(ChunkManager chunks, Vector3 center, float radius, float height)
    {
        var (x, y, z) = center.BlockCell();
        if (BlockType.IsSolid(chunks.GetBlockGlobal(x, y, z))
            || FlightSteering.GroundBelow(chunks, center, center.Y, PterodactylConfig.ColumnProbeBlocks) is not { } depth)
            return null;
        var floor = center.Y - depth;
        var up = 1;
        while (up < PterodactylConfig.ColumnProbeBlocks && !BlockType.IsSolid(chunks.GetBlockGlobal(x, y + up, z))) up++;
        var over = MathF.Min(height, y + up - floor - PterodactylConfig.CeilingRoomBlocks);
        if (over < PterodactylConfig.LowestCircleBlocks) return null;

        var circle = new WingCircle(new Vector3(center.X, floor + over, center.Z), radius);
        for (var i = 0; i < PterodactylConfig.CirclePoints; i++)
            if (!ClearAt(chunks, circle.PointAt(i * MathF.Tau / PterodactylConfig.CirclePoints), PterodactylConfig.WingHalfSpan))
                return null;
        return circle;
    }
}

/// <summary>A level circle in the air: its <paramref name="Center"/> and its <paramref name="Radius"/>.</summary>
internal readonly record struct WingCircle(Vector3 Center, float Radius)
{
    /// <summary>The point of it at <paramref name="angle"/>, from +X toward +Z.</summary>
    public Vector3 PointAt(float angle) => Center + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * Radius;

    /// <summary>The angle at which <paramref name="position"/> lies round it.</summary>
    public float AngleOf(Vector3 position) => MathF.Atan2(position.Z - Center.Z, position.X - Center.X);
}
