using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Particles;

/// <summary>
/// One underwater billboard of a <see cref="BubbleProfile"/>: by default an exhaled bubble that
/// rises off the player's mouth while the eye is submerged, wobbles sideways as it climbs, and
/// pops the moment it reaches the water surface (or when its time runs out); a vent bubble and a
/// mote of marine snow move by the same rules. Pure CPU state; drawn batched by
/// <see cref="BubbleParticleRenderer"/>. Main thread only, like every other entity.
/// </summary>
public sealed class BubbleParticle
{
    public Vector3 Position { get; private set; }
    public float Size { get; private set; }
    public bool IsAlive { get; private set; } = true;

    /// <summary>Fade multiplier 0..1: eases in at spawn, eases out at end of life.</summary>
    public float Alpha
    {
        get
        {
            var fadeIn = MathUtils.Clamp01(_age / FadeInSeconds);
            var fadeOut = 1f - MathUtils.Clamp01(
                (_age - (_lifetime - ParticleConfig.BubbleFadeSeconds))
                / ParticleConfig.BubbleFadeSeconds);
            return MathF.Min(fadeIn, fadeOut) * _opacity;
        }
    }

    private const float FadeInSeconds = 0.15f;

    private Vector3 _velocity;
    private float _age;
    private readonly float _lifetime;
    private readonly float _grow;
    private readonly float _rise;
    private readonly float _opacity;
    private readonly float _wobblePhase;
    private readonly float _wobbleFreq;
    private readonly float _wobbleAmp;

    public BubbleParticle(Vector3 position, Random? random = null) : this(position, BubbleProfile.Exhale, random)
    {
    }

    public BubbleParticle(Vector3 position, in BubbleProfile profile, Random? random = null)
    {
        var rng = random ?? Random.Shared;
        Position = position;
        Size = profile.Size * (0.7f + 0.6f * rng.NextSingle());
        _lifetime = profile.Lifetime * (0.7f + 0.6f * rng.NextSingle());
        _grow = profile.Grow;
        _rise = profile.Rise;
        _opacity = profile.Opacity;
        _velocity = new Vector3(
            (rng.NextSingle() * 2f - 1f) * 0.2f * profile.Wobble,
            profile.Rise * (0.8f + 0.4f * rng.NextSingle()),
            (rng.NextSingle() * 2f - 1f) * 0.2f * profile.Wobble);
        _wobblePhase = rng.NextSingle() * MathF.Tau;
        _wobbleFreq = 2f + rng.NextSingle() * 2f;
        _wobbleAmp = (0.25f + rng.NextSingle() * 0.25f) * profile.Wobble;
    }

    /// <summary>
    /// Advances the bubble. Returns false once it should be removed: on timeout, or the
    /// moment its center reaches the fluid surface above it (popping out of the water).
    /// A bubble found in a cell with no fluid has already left the water, so it pops too.
    /// </summary>
    public bool Update(float deltaTime, ChunkManager chunks)
    {
        if (!IsAlive) return false;
        if (deltaTime <= 0f || chunks == null) return true;

        _age += deltaTime;
        if (_age >= _lifetime)
        {
            IsAlive = false;
            return false;
        }

        _velocity.Y = MathUtils.Damp(_velocity.Y, _rise, ParticleConfig.BubbleDrag, deltaTime);

        Position += _velocity * deltaTime;
        Position += new Vector3(
            MathF.Sin(_age * _wobbleFreq + _wobblePhase) * _wobbleAmp * deltaTime,
            0f,
            MathF.Cos(_age * _wobbleFreq * 0.8f + _wobblePhase) * _wobbleAmp * deltaTime);
        Size += _grow * deltaTime;

        var (cellX, cellY, cellZ) = Position.BlockCell();
        var surface = chunks.GetFluidSurfaceGlobal(cellX, cellY, cellZ);
        if (Position.Y >= surface)
        {
            IsAlive = false;
            return false;
        }

        return true;
    }
}
