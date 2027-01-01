using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Player;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's own gravity for a player whose client stopped reporting: the movement rules only ever judge the states a
/// client sends (<see cref="MovementRules"/>), so a client that froze or stalled in mid-air would otherwise leave its body
/// hanging there, out of reach of the hover rule and of its fall. Once no state has been accepted for
/// <see cref="NetworkConfig.NetStaleStateFallSeconds"/>, a living, non-flying body that is not grounded, held by a platform
/// mob, on a vine or rope or in water falls at the client's own <see cref="PlayerPhysics.Gravity"/> until something solid stops it; the fall
/// tracker then bills its landing like any other, and the client is corrected to where the body came down. GL-free; main
/// thread only, since it reads the live chunk map.
/// </summary>
public static class StaleStateGravity
{
    /// <summary>
    /// Whether the server's gravity takes over <paramref name="player"/>'s body now (<paramref name="now"/> is the
    /// server clock): alive, not flying, its last accepted state older than
    /// <see cref="NetworkConfig.NetStaleStateFallSeconds"/>, its cells loaded, and nothing holding it up.
    /// </summary>
    public static bool Applies(ServerPlayer player, double now, ChunkManager chunks, IReadOnlyList<Mob>? platforms)
    {
        if (player.IsDead || player.Flying) return false;
        if (now - player.LastStateAt < NetworkConfig.NetStaleStateFallSeconds) return false;
        var eye = player.Position;
        if (!PlayerBodyProbe.IsKnown(eye, chunks)) return false;
        if (PlayerBodyProbe.Grounded(eye, chunks) || PlayerBodyProbe.InWater(eye, chunks)) return false;
        // On a vine or a rope the client's own physics lets gravity go too
        if (PlayerBodyProbe.OnClimbable(eye, chunks)) return false;
        // A body its client left hanging from a ledge stays held there, as one left standing stays on its ground
        if (player.HoldsLedge(chunks)) return false;
        // So does one its client left hanging on a hook's rope
        if (player.Grapple.Anchor != null) return false;
        return platforms == null || !MobPlatforms.Supports(platforms, eye);
    }

    /// <summary>
    /// One tick of the fall from <paramref name="eye"/>: <paramref name="fallSpeed"/> (blocks per second, downward) grows by
    /// gravity and the body sweeps down by it through the client's own collision sweep
    /// (<see cref="BodyCollision.MoveOnAxis"/>), stopping on the first solid cell it would enter. Returns the new eye and
    /// whether the body came to rest on something (the fall speed is then 0).
    /// </summary>
    public static Vector3 Step(Vector3 eye, ref float fallSpeed, float deltaTime, ChunkManager chunks, out bool landed)
    {
        fallSpeed += PlayerPhysics.Gravity * deltaTime;
        eye = BodyCollision.MoveOnAxis(eye, -fallSpeed * deltaTime, 1, chunks, out landed);
        if (landed) fallSpeed = 0f;
        return eye;
    }
}
