using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The wings of the giant wasps: a loop held round each (<see cref="WorldSounds.Hold"/>), a harsher and louder one round
/// those after somebody, and higher the harder they fly. Read off the anger and the speed of the wasps a side shows, so
/// nothing of it is on the wire.
/// </summary>
internal sealed class WaspBuzz(WorldSounds sounds)
{
    /// <summary>One frame of every wasp's wings.</summary>
    public void Tick(IReadOnlyList<Animal> animals)
    {
        foreach (var animal in animals)
        {
            if (animal is not GiantWasp { IsDying: false } wasp) continue;
            var (group, volume) = wasp.IsChasing
                ? (SfxLibrary.WaspAngryBuzzGroup, WaspConfig.AngryBuzzVolume)
                : (SfxLibrary.WaspBuzzGroup, WaspConfig.BuzzVolume);
            sounds.Hold(group, wasp.Position, volume, WaspConfig.BuzzRangeBlocks, Pitch(wasp.Velocity.Length()));
        }
    }

    private static float Pitch(float speed)
    {
        const float cruise = WaspConfig.CruiseSpeed;
        const float dive = cruise * WaspConfig.DiveSpeedFactor;
        return speed <= cruise
            ? MathUtils.Lerp(WaspConfig.BuzzHoverPitch, 1f, speed / cruise)
            : MathUtils.Lerp(1f, WaspConfig.BuzzDivePitch, MathUtils.Clamp01((speed - cruise) / (dive - cruise)));
    }
}
