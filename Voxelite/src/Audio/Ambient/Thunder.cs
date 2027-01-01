using System.Collections.Generic;
using VoxelEngine.Weather;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// The thunder after each strike of <see cref="Lightning"/>: a strike's distance is a pure function of its slot, like the
/// strike itself, so every client under one storm hears the same clap the same moment after the flash with nothing on the
/// wire. The farther it struck the later, softer and duller it comes. Main thread only.
/// </summary>
internal sealed class Thunder
{
    private readonly List<(double At, float Distance)> _coming = [];
    private long _lastSlot = long.MaxValue;

    /// <summary>One frame at lighting clock <paramref name="time"/> under a storm of <paramref name="storm"/>: notes a strike
    /// and plays the claps that are due, at <paramref name="loudness"/> (0..1, what the ground over the eye lets through).</summary>
    internal void Update(double time, float storm, float loudness, WorldSounds sounds)
    {
        var slot = Lightning.SlotAt(time);
        // Every slot is asked once; a clock that jumped (a night slept through) brings no thunder from the time between
        if (slot > _lastSlot + 1 || slot < _lastSlot) _coming.Clear();
        if (slot != _lastSlot && Lightning.Strikes(slot, storm))
        {
            var distance = Lightning.DistanceOf(slot);
            _coming.Add((time + MathUtils.Lerp(AudioConfig.ThunderNearSeconds, AudioConfig.ThunderFarSeconds, distance), distance));
        }
        _lastSlot = slot;

        for (var i = _coming.Count - 1; i >= 0; i--)
        {
            if (time < _coming[i].At) continue;
            Clap(_coming[i].Distance, loudness, sounds);
            _coming.RemoveAt(i);
        }
    }

    private static void Clap(float distance, float loudness, WorldSounds sounds)
    {
        var volume = MathUtils.Lerp(1f, AudioConfig.ThunderFarVolume, distance) * loudness;
        if (volume <= AudioConfig.ThunderSilentVolume) return;
        var group = distance < AudioConfig.ThunderNearShare ? SfxLibrary.ThunderNearGroup : SfxLibrary.ThunderFarGroup;
        sounds.Play(group, volume, MathUtils.Lerp(1.08f, 0.88f, distance));
    }
}
