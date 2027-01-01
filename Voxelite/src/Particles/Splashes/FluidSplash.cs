using System;
using System.Numerics;

namespace VoxelEngine.Particles.Splashes;

/// <summary>
/// One splash standing on a fluid where a body fell in, GL-free: how big it is, how long it stands and how far its sheet,
/// its fingers and its jet have risen, from the body and the speed it fell at. <see cref="FluidSplashMesh"/> gives it its
/// shape. Main thread only.
/// </summary>
internal sealed class FluidSplash
{
    /// <summary>The fluid it is thrown up from.</summary>
    public ushort FluidId { get; }

    /// <summary>The surface point the body fell through.</summary>
    public Vector3 Position { get; }

    /// <summary>Its size against that of a player falling in at full speed.</summary>
    public float Size { get; }

    /// <summary>Whether a jet rises in the middle of the crown.</summary>
    public bool HasJet { get; }

    /// <summary>Seconds it stands.</summary>
    public float Life { get; }

    /// <summary>0..1, fixed for life: no two have the same fingers.</summary>
    public float Seed { get; }

    /// <summary>Seconds since the body fell in.</summary>
    public float Age { get; private set; }

    /// <summary>The share of its life gone, 0..1.</summary>
    public float Progress => MathUtils.Clamp01(Age / Life);

    /// <summary>How far the sheet between the fingers stands, 0..1: first up and first down again.</summary>
    public float Sheet => Throw(Progress, 0f, 0.26f, 0.8f);

    /// <summary>How far the fingers stand, 0..1.</summary>
    public float Fingers => Throw(Progress, 0f, 0.36f, 0.97f);

    /// <summary>How far the jet stands, 0..1: it follows the crown, as the hole the body left closes.</summary>
    public float Jet => Throw(Progress, 0.08f, 0.46f, 1f);

    private FluidSplash(ushort fluidId, Vector3 position, float speed, float scale, float seed)
    {
        var strength = MathUtils.ImpactStrength(speed, ParticleConfig.FluidSplashMinSpeed, ParticleConfig.FluidSplashFullSpeed);
        FluidId = fluidId;
        Position = position;
        Seed = seed;
        // A wide body throws more fluid, but not as many times more as it is wide
        Size = MathF.Min(MathF.Sqrt(scale), ParticleConfig.FluidSplashMostScale)
               * MathUtils.Lerp(ParticleConfig.FluidSplashLeastSize, 1f, strength);
        HasJet = scale >= ParticleConfig.FluidSplashJetMinScale;
        Life = MathUtils.Lerp(ParticleConfig.FluidSplashMinSeconds, ParticleConfig.FluidSplashMaxSeconds, strength);
    }

    /// <summary>The splash of a body <paramref name="scale"/> times a player's width falling in at <paramref name="speed"/>
    /// blocks a second, or null when it only waded in.</summary>
    public static FluidSplash? Of(ushort fluidId, Vector3 position, float speed, float scale, float seed) =>
        speed >= ParticleConfig.FluidSplashMinSpeed && scale > 0f ? new FluidSplash(fluidId, position, speed, scale, seed) : null;

    /// <summary>Ages it; false once it is over.</summary>
    public bool Update(float deltaTime)
    {
        Age += deltaTime;
        return Age < Life;
    }

    // Something thrown at `start`, highest at `peak` and back down at `end`: slowing on the way up, gaining on the way down
    private static float Throw(float at, float start, float peak, float end)
    {
        if (at <= start || at >= end) return 0f;
        var off = at < peak ? (peak - at) / (peak - start) : (at - peak) / (end - peak);
        return 1f - off * off;
    }
}
