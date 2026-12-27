using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.Wildlife.Sky;

/// <summary>
/// Where a <see cref="SkyManta"/> hovers beside somebody: low over the ground or past an island's edge, its horns and wings
/// clear of them, in their sight and in reach to feed, saddle and mount it. GL-free; main thread only.
/// </summary>
public static class MantaHover
{
    private const int Directions = 8;
    private static readonly float[] Lifts = [0f, 1f, 2f];

    /// <summary>The body center beside the player whose feet are at <paramref name="feet"/>, the horizontal direction
    /// <paramref name="toward"/> tried first, or null when nothing near them is free. Room for the wings goes before the
    /// direction.</summary>
    public static Vector3? Find(Vector3 feet, Vector3 toward, float distance, Vector3 halfExtents, ChunkManager chunks)
    {
        var eye = feet + Vector3.UnitY * Camera.EyeHeight;
        var start = MathF.Atan2(toward.Z, toward.X);
        for (var tight = 0; tight < 2; tight++)
        {
            var wings = tight == 0 ? SkyMantaConfig.WingRoomBlocks : SkyMantaConfig.TightRoomBlocks;
            var room = halfExtents + new Vector3(wings, 0f, wings);
            for (var d = 0; d < Directions; d++)
            {
                // To either side of the wanted direction by turns
                var step = (d + 1) / 2 * (d % 2 == 0 ? -1 : 1);
                var (sin, cos) = MathF.SinCos(start + step * MathF.Tau / Directions);
                foreach (var lift in Lifts)
                {
                    var spot = feet + new Vector3(cos * distance, SkyMantaConfig.HoverRiseBlocks + lift, sin * distance);
                    if (!BoxSweep.IsColliding(spot, room, chunks) && !BlockRaycaster.SegmentHitsBlock(eye, spot, chunks))
                        return spot;
                }
            }
        }
        return null;
    }

    /// <summary>Whether hovering at <paramref name="spot"/> still suits somebody whose feet are now at
    /// <paramref name="feet"/>.</summary>
    public static bool Serves(Vector3 spot, Vector3 feet)
    {
        var off = spot - feet;
        return new Vector2(off.X, off.Z).Length() is >= SkyMantaConfig.HoverNearBlocks and <= SkyMantaConfig.HoverFarBlocks
               && MathF.Abs(off.Y - SkyMantaConfig.HoverRiseBlocks) <= Lifts[^1] + 0.5f;
    }
}
