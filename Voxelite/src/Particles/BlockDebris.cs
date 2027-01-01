using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Graphics;

namespace VoxelEngine.Particles;

/// <summary>
/// One chunk of mining debris: a small cube textured as the block it broke off from.
/// Pops out on a mining hit, falls under gravity, bounces off the terrain and fades out. One given a rest (a dead
/// mob's blood) first lies where it landed for that long, spread flat like a stain, and only then fades.
/// Pure CPU state — <see cref="Rendering.Actors.ObjectPasses"/> draws the live set through the
/// shared <see cref="BlockCubeCache"/>. Main thread only, like every other entity.
/// </summary>
public class BlockDebris
{
    /// <summary>Block the cube renders as (see <see cref="BlockCubeCache"/>); air for a
    /// <see cref="DebrisLook.Color"/> chip.</summary>
    public ushort BlockId { get; }

    /// <summary>Which cached cube draws the chip: the whole block (a mining chip), its surface
    /// (dust) or a plain color (goo).</summary>
    public DebrisLook Look { get; }

    /// <summary>
    /// The plain path's <c>uBiomeTint</c> for this cube: a biome-tinted block's tint sampled at
    /// the cell it chipped off (<see cref="BiomeTint.CellTint"/>), so the chips match the
    /// terrain they fly out of; a color chip's own color (<see cref="BiomeTint.VertexTint"/>);
    /// white for every other block.
    /// </summary>
    public Vector3 Tint { get; }

    public Vector3 Position { get; private set; }

    /// <summary>Edge length of the cube, in blocks.</summary>
    public float Size { get; }

    /// <summary>Spin about Y, in radians.</summary>
    public float Spin { get; private set; }

    /// <summary>Tumble about X, in radians.</summary>
    public float Tumble { get; private set; }

    /// <summary>Whether the debris has come to rest and is fading out.</summary>
    public bool IsLanded { get; private set; }

    /// <summary>Whether the debris is still alive (false once faded or timed out).</summary>
    public bool IsAlive { get; private set; } = true;

    /// <summary>Fade multiplier 0..1: snaps in at spawn, eases out at end of life or after landing.</summary>
    public float Alpha
    {
        get
        {
            var fadeIn = MathUtils.Clamp01(_age / FadeInSeconds);
            var fadeOut = 1f - MathUtils.Clamp01(
                (_age - (_lifetime - ParticleConfig.BlockDebrisFadeSeconds))
                / ParticleConfig.BlockDebrisFadeSeconds);
            if (IsLanded)
                fadeOut = MathF.Min(fadeOut,
                    1f - MathUtils.Clamp01((_landAge - _restSeconds) / ParticleConfig.BlockDebrisFadeSeconds));
            return MathF.Min(fadeIn, fadeOut);
        }
    }

    /// <summary>The tint the chip is drawn with: its <see cref="Tint"/>, darkened as a resting chip settles into a
    /// stain.</summary>
    public Vector3 DrawTint => Tint * MathUtils.Lerp(1f, StainShade, Flat);

    /// <summary>Whether the chip lies where it lands for a while before fading (a dead mob's blood).</summary>
    public bool Rests => _restSeconds > 0f;

    /// <summary>How far a resting chip has spread flat on what it landed on, 0..1: only one with a rest does, over
    /// its first moment on the ground.</summary>
    public float Flat => IsLanded && (Rests || Look == DebrisLook.Droplet) ? MathUtils.SmoothStep(_landAge / FlattenSeconds) : 0f;

    /// <summary>
    /// The chip's model matrix for a unit cube: its size, tumble, spin and place. A resting chip (<see cref="Flat"/>)
    /// lies down instead: it stops tumbling, spreads wider and thinner and sinks onto the ground it rests on, so a
    /// droplet of blood ends as a stain.
    /// </summary>
    public Matrix4x4 ModelMatrix
    {
        get
        {
            var flat = Flat;
            if (Look == DebrisLook.Droplet && IsLanded)
            {
                // Anchor to the contact plane, with a tiny per-stain bias for overlaps.
                var diameter = Size * (1f + JuiceConfig.SplatSpread * flat);
                var ground = Position.Y - HalfExtent + 0.002f + 0.001f * MathF.Sin(Spin);
                return Matrix4x4.CreateScale(diameter, Size * 0.04f, diameter)
                       * Matrix4x4.CreateRotationY(Spin)
                       * Matrix4x4.CreateTranslation(Position.X, ground, Position.Z);
            }
            var height = Size * (1f - FlatSquash * flat);
            var width = Size * (1f + FlatSpread * flat);
            return Matrix4x4.CreateScale(width, height, width)
                   * Matrix4x4.CreateRotationX(Tumble * (1f - flat))
                   * Matrix4x4.CreateRotationY(Spin)
                   * Matrix4x4.CreateTranslation(Position - new Vector3(0f, (Size - height) * 0.5f * flat, 0f));
        }
    }

    private const float FadeInSeconds = 0.08f;
    // A resting chip takes this long to spread, ending this much thinner and wider
    private const float FlattenSeconds = 0.15f;
    private const float FlatSquash = 0.8f;
    private const float FlatSpread = 0.9f;
    // Spilled blood darkens as it settles: the share of its color a stain keeps
    private const float StainShade = 0.68f;

    private Vector3 _velocity;
    private float _age;
    private readonly float _lifetime;
    private float _landAge;
    private readonly float _restSeconds;
    private readonly float _spinSpeed;
    private readonly float _tumbleSpeed;

    private float HalfExtent => Size * 0.5f;

    /// <param name="blockId">The block the chip is textured as.</param>
    /// <param name="position">Spawn center, in world blocks.</param>
    /// <param name="toss">Launch velocity; null launches with the chip's own random scatter.</param>
    /// <param name="size">Edge length of the chip; null rolls a random size.</param>
    /// <param name="random">Randomness source; <see cref="Random.Shared"/> when null.</param>
    /// <param name="tint">Per-chip color multiplier (a biome tint); null leaves it untinted.</param>
    /// <param name="look">Which cached cube the chip is drawn with.</param>
    /// <param name="pop">True (a mining chip) adds the random upward pop every chip leaves the
    /// block with on top of <paramref name="toss"/>; false launches at exactly
    /// <paramref name="toss"/>, so a caller that scales the launch (landing dust) owns the whole of it.</param>
    /// <param name="restSeconds">How long the chip lies where it landed before it fades (blood); 0 fades at once.</param>
    public BlockDebris(ushort blockId, Vector3 position, Vector3? toss = null, float? size = null, Random? random = null,
        Vector3? tint = null, bool pop = true, DebrisLook look = DebrisLook.Block, float restSeconds = 0f)
    {
        _restSeconds = MathF.Max(0f, restSeconds);
        var rng = random ?? Random.Shared;
        BlockId = blockId;
        Look = look;
        Tint = tint ?? Vector3.One;
        Position = position;
        Size = size ?? ParticleConfig.BlockDebrisSize * (0.7f + 0.6f * rng.NextSingle());
        // The rest is time on the ground, on top of the flight the lifetime allows
        _lifetime = ParticleConfig.BlockDebrisLifetime * (0.7f + 0.6f * rng.NextSingle()) + _restSeconds;

        Spin = rng.NextSingle() * MathF.Tau;
        Tumble = rng.NextSingle() * MathF.Tau;
        _spinSpeed = (rng.NextSingle() * 2f - 1f) * 6f;
        _tumbleSpeed = (rng.NextSingle() * 2f - 1f) * 6f;

        if (!pop)
        {
            _velocity = toss ?? Vector3.Zero;
            return;
        }

        var angle = rng.NextSingle() * MathF.Tau;
        var horizontalSpeed = 0.8f + rng.NextSingle() * 1.8f;
        _velocity = new Vector3(
            MathF.Cos(angle) * horizontalSpeed,
            2f + rng.NextSingle() * 2f,
            MathF.Sin(angle) * horizontalSpeed);
        if (toss.HasValue)
            _velocity += toss.Value;
    }

    /// <summary>
    /// Advances the debris. Returns false once it should be removed.
    /// Falls under gravity, collides axis by axis like the item drops, bounces light
    /// impacts and rests on hard ones, then fades in place. Sinks slowly through water.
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

        if (IsLanded)
        {
            _landAge += deltaTime;
            // A resting chip lies still
            if (!Rests && Look != DebrisLook.Droplet) Spin += _spinSpeed * 0.2f * deltaTime;
            if (_landAge >= _restSeconds + ParticleConfig.BlockDebrisFadeSeconds)
            {
                IsAlive = false;
                return false;
            }
            return true;
        }

        var (fluidX, fluidY, fluidZ) = Position.BlockCell();
        var submerged = Position.Y < chunks.GetFluidSurfaceGlobal(fluidX, fluidY, fluidZ);

        _velocity.Y = BodyMotion.SinkOrFall(_velocity.Y, submerged, deltaTime);

        var movement = _velocity * deltaTime;
        var half = new Vector3(HalfExtent);

        Position = BoxSweep.MoveOnAxis(Position, movement.X, 0, half, chunks, out var hitX);
        Position = BoxSweep.MoveOnAxis(Position, movement.Z, 2, half, chunks, out var hitZ);
        Position = BoxSweep.MoveOnAxis(Position, movement.Y, 1, half, chunks, out var hitY);

        if (hitX) _velocity.X = 0f;
        if (hitZ) _velocity.Z = 0f;

        if (hitY)
        {
            if (_velocity.Y < 0f)
            {
                var impact = -_velocity.Y;
                _velocity.Y = Look == DebrisLook.Droplet ? 0f : BodyMotion.Bounce(impact, submerged, BodyMotion.HeavyBounceThreshold, BodyMotion.HeavyBounceDamping);
                if (_velocity.Y == 0f)
                {
                    IsLanded = true;
                    _landAge = 0f;
                }
            }
            else
            {
                _velocity.Y = 0f;
            }
        }

        if (IsLanded)
        {
            BodyMotion.DampOnGround(ref _velocity, deltaTime);
        }

        Spin += _spinSpeed * deltaTime;
        Tumble += _tumbleSpeed * deltaTime;

        return true;
    }
}
