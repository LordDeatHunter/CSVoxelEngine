using System;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Particles.Sprites;

/// <summary>
/// One live sprite particle: where it is, how it flies (its <see cref="SpriteParticleKind"/>'s forces, or a
/// <see cref="SpiralPath"/> instead) and how far through its life it is. GL-free; main thread only.
/// </summary>
public sealed class SpriteParticle
{
    // Radians a second a swaying particle swings at
    private const float SwayRate = 2.6f;

    private readonly float _life;
    private readonly float _swayPhase;
    private readonly SpiralPath? _path;
    private float _age;
    private Vector3 _velocity;

    internal SpriteParticle(SpriteParticleKind kind, Vector3 position, Vector3 velocity, Vector3 tint, Random random,
        SpiralPath? path = null)
    {
        Kind = kind;
        Tint = tint;
        _life = MathUtils.Lerp(kind.Life.X, kind.Life.Y, random.NextSingle());
        _swayPhase = random.NextSingle() * MathF.Tau;
        _path = path;
        _velocity = velocity;
        Position = path?.At(0f) ?? position;
        if (path is { } spiral) _velocity = spiral.At(0.02f) - Position;
    }

    public SpriteParticleKind Kind { get; }
    public Vector3 Position { get; private set; }

    /// <summary>What its texels are multiplied by (sRGB).</summary>
    public Vector3 Tint { get; }

    /// <summary>Its size as a share of its kind's: below 1 only for a toned-down piece of a weak bow shot.</summary>
    internal float Size { get; init; } = 1f;

    /// <summary>Its opacity as a share of its kind's.</summary>
    internal float Opacity { get; init; } = 1f;

    /// <summary>The share of its life gone, 0..1.</summary>
    public float Progress => MathUtils.Clamp01(_age / _life);

    /// <summary>Half the quad's height and width as vectors, for one laid flat in the world; zero for any other.</summary>
    internal (Vector3 Axis, Vector3 Side) Plane { get; init; }

    /// <summary>Moves it on by <paramref name="deltaTime"/> in <paramref name="wind"/> (blocks per second over x and z);
    /// false once its life is over.</summary>
    internal bool Update(float deltaTime, Vector2 wind)
    {
        _age += deltaTime;
        if (_age >= _life) return false;
        if (_path is { } path)
        {
            var next = path.At(Progress);
            _velocity = next - Position;
            Position = next;
            return true;
        }

        _velocity.Y -= Kind.Gravity * deltaTime;
        _velocity *= MathF.Exp(-Kind.Drag * deltaTime);
        var (sin, cos) = MathF.SinCos(_age * SwayRate + _swayPhase);
        Position += (_velocity + new Vector3(sin * Kind.Sway + wind.X * Kind.Wind, Kind.Rise,
            cos * Kind.Sway + wind.Y * Kind.Wind)) * deltaTime;
        return true;
    }

    /// <summary>The quad it is drawn as this frame.</summary>
    internal SpellSprite ToSprite() =>
        new(Position, Kind.Blocks * Size, Kind.Id, false, Kind.Loops ? _age : Progress, Tint, Kind.AlphaAt(Progress) * Opacity)
        {
            Axis = Kind.Along ? _velocity.NormalizeSafeOr(Vector3.UnitY, 1e-10f) * (Kind.Blocks * Size * 0.5f) : Plane.Axis,
            Side = Kind.Along ? Vector3.Zero : Plane.Side,
        };
}
