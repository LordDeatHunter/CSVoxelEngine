using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The buzz of the giant wasps nearest to the listener: the locusts' clip at a wasp's pitch, louder and higher from one
/// that is after somebody. Every side plays its own from the wasps it shows, so nothing of it is on the wire.
/// </summary>
internal sealed class WaspBuzz(WorldSounds sounds)
{
    private readonly List<(float Distance, GiantWasp Wasp)> _near = [];
    private float _in;

    /// <summary>Plays the next pass of the buzz once the last one is over.</summary>
    public void Tick(float deltaTime, IReadOnlyList<Animal> animals, Vector3 listener)
    {
        _in -= deltaTime;
        if (_in > 0f) return;
        _in = WaspConfig.BuzzGapSeconds;

        _near.Clear();
        foreach (var animal in animals)
        {
            if (animal is not GiantWasp { IsDying: false } wasp) continue;
            var distance = Vector3.Distance(wasp.Position, listener);
            if (distance <= WaspConfig.BuzzRangeBlocks) _near.Add((distance, wasp));
        }

        _near.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        for (var i = 0; i < _near.Count && i < WaspConfig.BuzzVoices; i++)
        {
            var wasp = _near[i].Wasp;
            var (pitch, volume) = wasp.IsChasing
                ? (WaspConfig.AngryBuzzPitch, WaspConfig.AngryBuzzVolume)
                : (WaspConfig.BuzzPitch, WaspConfig.BuzzVolume);
            sounds.PlayAt(SfxLibrary.LocustBuzzGroup, wasp.Position, volume: volume,
                pitch: pitch + (Random.Shared.NextSingle() * 2f - 1f) * WaspConfig.BuzzPitchSpread);
        }
    }
}
