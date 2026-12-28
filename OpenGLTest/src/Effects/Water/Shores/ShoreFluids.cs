using System;
using System.Collections.Generic;

namespace VoxelEngine.Effects.Water.Shores;

/// <summary>The fluids that have waves (<see cref="BlockType.Waves"/>), each with the number the shore field and the world
/// shader know it by: its place in <see cref="Profiles"/>.</summary>
public sealed class ShoreFluids
{
    /// <summary>The most fluids with waves (<c>MaxShoreFluids</c> in the world shader).</summary>
    public const int Max = 8;

    private readonly List<(ushort Block, ShoreProfile Profile)> _all = [];

    public ShoreFluids()
    {
        for (var id = 0; id < BlockType.ById.Length; id++)
            if (BlockType.ById[id]?.Waves is { } profile) _all.Add(((ushort)id, profile));
        if (_all.Count > Max) throw new InvalidOperationException($"{_all.Count} fluids with flow.waves, but at most {Max} can have them.");
    }

    /// <summary>The fluids by number.</summary>
    public IReadOnlyList<(ushort Block, ShoreProfile Profile)> Profiles => _all;

    /// <summary>The number of a fluid, or -1 when it has no waves.</summary>
    public int NumberOf(ushort fluid)
    {
        for (var i = 0; i < _all.Count; i++)
            if (_all[i].Block == fluid) return i;
        return -1;
    }
}
