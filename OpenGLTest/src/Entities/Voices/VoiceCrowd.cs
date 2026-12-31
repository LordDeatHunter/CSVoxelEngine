using System;
using System.Collections.Generic;

namespace VoxelEngine.Entities.Voices;

/// <summary>
/// Keeps a pack from becoming a wall of sound: mobs that make the same sound (a <see cref="ClipSound"/>'s group) within a
/// moment of each other get quieter one after another, and past <see cref="AudioConfig.VoiceCrowdMax"/> of them the next is
/// silent. One mob alone is always heard in full, however fast it strikes. Main thread only.
/// </summary>
internal sealed class VoiceCrowd
{
    private sealed class Heard
    {
        public Mob? Last;
        public float Others;
    }

    private readonly Dictionary<string, Heard> _groups = [];

    /// <summary>Lets the sounds of the past moment be forgotten.</summary>
    public void Tick(float deltaTime)
    {
        foreach (var heard in _groups.Values)
        {
            heard.Others = MathF.Max(0f, heard.Others - deltaTime / AudioConfig.VoiceCrowdForgetSeconds);
            if (heard.Others <= 0f) heard.Last = null;
        }
    }

    /// <summary><paramref name="mob"/> is about to make the sound <paramref name="group"/>: how loud (0..1) among the others
    /// that just made it.</summary>
    public float Join(string group, Mob mob)
    {
        if (!_groups.TryGetValue(group, out var heard)) _groups[group] = heard = new Heard();
        if (heard.Last == null || ReferenceEquals(heard.Last, mob))
        {
            heard.Last = mob;
            heard.Others = MathF.Max(heard.Others, 1f);
            return 1f;
        }
        if (heard.Others >= AudioConfig.VoiceCrowdMax) return 0f;
        var loud = 1f / (1f + AudioConfig.VoiceCrowdDamping * heard.Others);
        heard.Last = mob;
        heard.Others++;
        return loud;
    }
}
