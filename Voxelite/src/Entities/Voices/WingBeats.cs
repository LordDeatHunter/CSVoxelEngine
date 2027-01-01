using VoxelEngine.Audio;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Entities.Voices;

/// <summary>
/// The wings of the flyers whose voice names them (<see cref="VoiceWings"/>: the giant wasp's buzz, the dragonfly's flutter):
/// a loop held round each while it flies, faster the harder it flies. All of a kind share one loop, as loud as the nearest
/// (<see cref="HeldLoops"/>), so a swarm is no louder than its nearest wasp. Read off the posture and the speed a side shows,
/// so nothing of it is on the wire.
/// </summary>
internal static class WingBeats
{
    /// <summary>Holds the wings of <paramref name="animal"/> this frame, softly when <paramref name="ridden"/> by the
    /// player on this side, who has them at the ear for minutes. Silent sitting, asleep or dying.</summary>
    public static void Hold(WorldSounds sounds, VoiceWings wings, FlyingAnimal animal, bool ridden)
    {
        if (animal.IsPerched || animal.IsAsleep || animal.IsDying || animal.Flight is not { } flight) return;
        var (group, volume) = animal.IsChasing ? (wings.ChaseSfx, wings.ChaseVolume) : (wings.Sfx, wings.Volume);
        var pitch = Pitch(wings, animal.Velocity.Length() / flight.CruiseSpeed);
        if (ridden)
        {
            volume *= AudioConfig.WingRiddenVolume;
            pitch = MathUtils.Lerp(1f, pitch, AudioConfig.WingRiddenPitchShare);
        }
        sounds.Hold(group, animal.Position, volume, wings.Range, pitch);
    }

    // At speed, a share of its cruise speed
    private static float Pitch(VoiceWings wings, float speed) => speed <= 1f
        ? MathUtils.Lerp(wings.HoverPitch, 1f, speed)
        : MathUtils.Lerp(1f, wings.DashPitch, MathUtils.Clamp01((speed - 1f) / (AudioConfig.WingDashSpeedFactor - 1f)));
}
