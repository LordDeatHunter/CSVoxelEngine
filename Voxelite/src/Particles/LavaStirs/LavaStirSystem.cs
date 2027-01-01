using System;
using System.Collections.Generic;

namespace VoxelEngine.Particles.LavaStirs;

/// <summary>
/// The live disturbances of the lava (GL-free): the ones a body makes this very frame (<see cref="Hold"/>, cleared by
/// <see cref="Begin"/>) and the ones it left behind, which spread and settle by themselves (<see cref="Leave"/>: a
/// wake's patch widening as it fades, a ring running outward or closing in). <see cref="LavaStirField"/> packs them for
/// the shader. With nothing stirring it holds nothing and costs nothing. Main thread only.
/// </summary>
public sealed class LavaStirSystem
{
    private readonly List<LavaStir> _held = [];
    private readonly List<Left> _left = [];
    private readonly List<LavaStir> _all = [];

    /// <summary>Every disturbance alive right now, the held ones first.</summary>
    public IReadOnlyList<LavaStir> Stirs => _all;

    /// <summary>Starts a frame: the held disturbances of the last one are gone.</summary>
    public void Begin() => _held.Clear();

    /// <summary>A disturbance that lasts this frame only: its maker holds it there.</summary>
    public void Hold(in LavaStir stir) => _held.Add(stir);

    /// <summary>
    /// A disturbance left behind: over <paramref name="seconds"/> its strength eases to nothing while its size (a disc's
    /// radius, a ring's radius) grows by <paramref name="spread"/> blocks (a negative spread closes a ring in). At the
    /// cap the oldest makes room.
    /// </summary>
    public void Leave(in LavaStir stir, float seconds, float spread)
    {
        if (!(seconds > 0f)) return;
        if (_left.Count >= SurfaceShadingConfig.LavaStirMax) _left.RemoveAt(0);
        _left.Add(new Left(stir, seconds, spread));
    }

    /// <summary>Ages what was left behind and rebuilds <see cref="Stirs"/>.</summary>
    public void Update(float deltaTime)
    {
        _all.Clear();
        _all.AddRange(_held);
        for (var i = _left.Count - 1; i >= 0; i--)
        {
            var left = _left[i];
            left.Age += deltaTime;
            if (left.Age >= left.Seconds)
            {
                _left.RemoveAt(i);
                continue;
            }
            _left[i] = left;
            _all.Add(At(left));
        }
    }

    /// <summary>What <paramref name="left"/> has become at its age: wider, and fainter the faster the older it is (its
    /// heat goes first, its heave and drag last).</summary>
    private static LavaStir At(in Left left)
    {
        var t = left.Age / left.Seconds;
        var fade = 1f - t * t;
        var grown = left.Spread * (1f - (1f - t) * (1f - t));
        var stir = left.Stir;
        return stir with
        {
            Radius = stir.RingRadius > 0f ? stir.Radius : MathF.Max(0.1f, stir.Radius + grown),
            RingRadius = stir.RingRadius > 0f ? MathF.Max(0.05f, stir.RingRadius + grown) : 0f,
            Flow = stir.Flow * fade,
            Swirl = stir.Swirl * fade,
            Heave = stir.Heave * fade,
            Heat = stir.Heat * (1f - t) * (1f - t),
        };
    }

    private struct Left(LavaStir stir, float seconds, float spread)
    {
        public readonly LavaStir Stir = stir;
        public readonly float Seconds = seconds;
        public readonly float Spread = spread;
        public float Age;
    }
}
