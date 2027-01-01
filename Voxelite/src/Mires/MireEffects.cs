using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Networking.Client;
using VoxelEngine.Particles;
using VoxelEngine.Player;

namespace VoxelEngine.Mires;

/// <summary>
/// What a body sinking into quicksand or deep mud sounds and looks like: the mire's own sound (<see cref="MireProfile.Sound"/>)
/// and a few clods of it as it goes in and while it works its way through. Like the water splashes, each side makes its own
/// from the bodies it sees, so every player near hears the same and nothing goes over the wire. Cosmetic: never on a server.
/// </summary>
internal sealed class MireEffects(ChunkManager chunks, WorldSounds sounds, BlockDebrisSystem debris)
{
    private const float ClodSpeed = 1.6f;
    private const float ClodSize = 0.07f;
    private const float StirVolume = 0.55f;

    private readonly MireTracker _own = new();

    /// <summary>One frame of every body near the eye: the local player, the other players and the mobs.</summary>
    public void Update(Camera camera, IReadOnlyList<RemotePlayer> others, IReadOnlyList<Mob> mobs)
    {
        var eye = camera.RenderEye;
        Follow(_own, camera.Position - new Vector3(0f, Camera.EyeHeight, 0f), PlayerPhysics.PlayerRadius,
            PlayerPhysics.PlayerHeight, !camera.IsFlying);
        for (var i = 0; i < others.Count; i++)
            if (IsNear(others[i].Eye, eye))
                Follow(others[i].MireTrack, others[i].Eye - new Vector3(0f, Camera.EyeHeight, 0f), PlayerPhysics.PlayerRadius,
                    PlayerPhysics.PlayerHeight, !others[i].IsDead);
        for (var i = 0; i < mobs.Count; i++)
            if (mobs[i].Harm.Mire && IsNear(mobs[i].Position, eye))
                Follow(mobs[i].MireTrack, mobs[i].Position - new Vector3(0f, mobs[i].BodyHalfHeight, 0f),
                    mobs[i].BodyHalfExtent, mobs[i].BodyHalfHeight * 2f, !mobs[i].IsDead);
    }

    private static bool IsNear(Vector3 at, Vector3 eye) =>
        Vector3.DistanceSquared(at, eye) <= MireConfig.EffectRange * MireConfig.EffectRange;

    private void Follow(MireTracker track, Vector3 feet, float halfWidth, float height, bool sinks)
    {
        var contact = sinks ? MireContact.Of(feet, halfWidth, height, chunks) : null;
        var stir = track.Step(contact != null, feet);
        if (stir == MireStir.None || contact is not { } mire) return;

        var surface = feet with { Y = feet.Y + mire.Depth };
        sounds.PlayAt(mire.Profile.Sound, surface, volume: stir == MireStir.Entered ? 1f : StirVolume);
        // The clods wear the mire's own tile; a body half over the bank throws none
        var (x, y, z) = (surface - new Vector3(0f, 0.5f, 0f)).BlockCell();
        var id = chunks.GetBlockGlobal(x, y, z);
        if (BlockType.MireOf(id) == null) return;
        debris.Puff(surface + new Vector3(0f, ClodSize, 0f), new Vector3(x, y, z), id,
            stir == MireStir.Entered ? MireConfig.EntryClods : MireConfig.StirClods, ClodSpeed, ClodSize);
    }
}
