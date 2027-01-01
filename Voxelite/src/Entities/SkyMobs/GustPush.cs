using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.SkyMobs;

/// <summary>
/// How far a <see cref="Galeraptor"/>'s wing gust may push a player along the ground: never past the island's edge.
/// The push is a knockback that slides to a stop (<see cref="PlayerPhysics.KnockbackSpeedFor"/>), so its length is
/// chosen before it starts: the wanted length, cut to end <see cref="GaleraptorConfig.GustEdgeMarginBlocks"/> short of
/// the first column along it with no ground close under the player's feet. A player at the brink is not pushed at
/// all; cells that are not loaded count as no ground. GL-free.
/// </summary>
public static class GustPush
{
    /// <summary>
    /// The blocks a player with its feet at <paramref name="feet"/> may be pushed along the horizontal
    /// <paramref name="direction"/>, at most <paramref name="wanted"/>: 0 when the ground ends within the margin, or
    /// with no direction.
    /// </summary>
    public static float SafeBlocks(ChunkManager chunks, Vector3 feet, Vector3 direction, float wanted)
    {
        direction.Y = 0f;
        if (wanted <= 0f || direction.LengthSquared() < 1e-6f) return 0f;
        direction = Vector3.Normalize(direction);

        var reach = wanted + GaleraptorConfig.GustEdgeMarginBlocks;
        for (var along = 0f; along <= reach; along += GaleraptorConfig.GustProbeStepBlocks)
        {
            if (Supported(chunks, feet + direction * along)) continue;
            return Math.Clamp(along - GaleraptorConfig.GustEdgeMarginBlocks, 0f, wanted);
        }
        return wanted;
    }

    /// <summary>The knockback speed that pushes a player <see cref="SafeBlocks"/> far.</summary>
    public static float SafeSpeed(ChunkManager chunks, Vector3 feet, Vector3 direction, float wanted) =>
        PlayerPhysics.KnockbackSpeedFor(SafeBlocks(chunks, feet, direction, wanted));

    /// <summary>A blow's knockback <paramref name="speed"/> on a player whose eye is at <paramref name="eye"/>, struck
    /// from <paramref name="from"/>, cut so that its slide ends on the ground too: no raptor blow shoves a player off
    /// an island.</summary>
    public static float CapSpeed(ChunkManager chunks, Vector3 eye, Vector3 from, float speed)
    {
        var feet = eye - new Vector3(0f, Camera.EyeHeight, 0f);
        var away = new Vector3(eye.X - from.X, 0f, eye.Z - from.Z);
        return SafeSpeed(chunks, feet, away, PlayerPhysics.KnockbackBlocksFor(speed));
    }

    // Whether a column has ground close under the feet height: a body there stands or lands at once, it does not fall
    private static bool Supported(ChunkManager chunks, Vector3 feet)
    {
        const float above = 0.5f;
        return FlightSteering.GroundBelow(chunks, feet, feet.Y + above, above + GaleraptorConfig.GustLedgeDropBlocks,
            fluidIsFloor: false) != null;
    }
}
