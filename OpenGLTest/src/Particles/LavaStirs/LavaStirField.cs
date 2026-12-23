using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Particles.LavaStirs;

/// <summary>
/// This frame's lava disturbances as the world shaders take them, GL-free: three vec4 each (<c>uLavaStirShape</c> =
/// center x, surface y, center z, radius; <c>uLavaStirFlow</c> = drag x, drag z, swirl, heave; <c>uLavaStirHeat</c> =
/// heat, ring radius, ring width, unused), at most <see cref="SurfaceShadingConfig.LavaStirMax"/> of them, the first
/// ones listed winning. Ones out of sight of the eye (<see cref="SurfaceShadingConfig.LavaStirViewBlocks"/>) are left
/// out, so lava far from any boss shades as it always did. <see cref="Pack"/> runs once a frame before the world
/// programs' frame uniforms are uploaded.
/// </summary>
public sealed class LavaStirField
{
    private readonly Vector4[] _shapes = new Vector4[SurfaceShadingConfig.LavaStirMax];
    private readonly Vector4[] _flows = new Vector4[SurfaceShadingConfig.LavaStirMax];
    private readonly Vector4[] _heats = new Vector4[SurfaceShadingConfig.LavaStirMax];

    /// <summary>Disturbances packed this frame.</summary>
    public int Count { get; private set; }

    public ReadOnlySpan<Vector4> Shapes => _shapes.AsSpan(0, Count);

    public ReadOnlySpan<Vector4> Flows => _flows.AsSpan(0, Count);

    public ReadOnlySpan<Vector4> Heats => _heats.AsSpan(0, Count);

    /// <summary>Packs <paramref name="stirs"/> for a view from <paramref name="eye"/>.</summary>
    public void Pack(IReadOnlyList<LavaStir> stirs, Vector3 eye)
    {
        Count = 0;
        for (var i = 0; i < stirs.Count && Count < _shapes.Length; i++)
        {
            var stir = stirs[i];
            var reach = SurfaceShadingConfig.LavaStirViewBlocks + stir.Reach;
            if (Vector3.DistanceSquared(stir.Center, eye) > reach * reach) continue;
            _shapes[Count] = new Vector4(stir.Center, stir.Radius);
            _flows[Count] = new Vector4(stir.Flow.X, stir.Flow.Y, stir.Swirl, stir.Heave);
            _heats[Count] = new Vector4(stir.Heat, stir.RingRadius, stir.RingWidth, 0f);
            Count++;
        }
    }
}
