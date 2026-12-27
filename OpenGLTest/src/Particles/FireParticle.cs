using System;
using System.Numerics;
using VoxelEngine.Effects.Sky;

namespace VoxelEngine.Particles;

public enum FireParticleKind : byte
{
    Ember,
    Smoke,

    /// <summary>A pale puff off lava that just hardened: drawn like smoke (blended, unlit) but
    /// lighter, quicker to rise and swell, and shorter lived.</summary>
    Steam,

    /// <summary>A free flame that rises and shrinks along a projectile trail.</summary>
    Flame,

    /// <summary>A puff of a corpse bloom's poison cloud: drawn like smoke but purple, large, slow to swell and
    /// barely rising, so the puffs hang as one cloud while each fades.</summary>
    Miasma,

    /// <summary>A grain of pollen floating over the meadows by day: tiny, pale yellow, long lived, drifting on the
    /// wind with barely any rise or fall (a surface biome's mote, <c>SurfaceClimate.Motes</c>).</summary>
    Pollen,

    /// <summary>A speck of dust blown over the dry lands by day: tiny, tan, carried along the wind.</summary>
    Dust,

    /// <summary>A flake of ash settling over the volcanic province: small, dark gray, slowly falling.</summary>
    Ash,

    /// <summary>A puff of the cloud boots' air jump ring: white, flung out flat from the jumper's feet and braked hard,
    /// shrinking to nothing over its brief life (<see cref="JuiceConfig.AirJumpPoofCount"/>).</summary>
    Cloud,

    /// <summary>A veil of the mist round a sky island's fall (<see cref="FallSpray"/>): white, large and faint, swelling as
    /// it sinks and drifts off.</summary>
    Mist,

    /// <summary>A pickup sparkle's star (<see cref="Juice.PickupSparkle"/>): a faint pixel star in its own tint, drawn
    /// additively, that grows dot -> plus -> hollow plus (<see cref="FireParticle.GlintFrame"/>) and goes out. It
    /// may wait a moment before it shows, so a burst's stars wink one after another.</summary>
    Glint,

    /// <summary>A plus of a heal aura (<see cref="HealAura"/>): a small pixel plus in three fixed greens with a dark
    /// edge, drawn in its own colors, that rises gently with a slight sway and fades out as it climbs. It may wait a
    /// moment before it shows, so an aura's pluses come up one after another.</summary>
    Heal,

    /// <summary>The faint green glow round a body a heal aura starts with: one large soft puff that swells a little
    /// and is gone again within the moment.</summary>
    HealGlow,
}

/// <summary>
/// One campfire particle: an ember (small, orange, fast rise, short life), a smoke puff
/// (larger, gray, slow rise, grows as it climbs) or a steam puff (pale, quick, brief). Pure CPU
/// state; drawn batched by <see cref="FireParticleRenderer"/>, which blends everything but an
/// ember like smoke. Main thread only.
/// </summary>
public sealed class FireParticle
{
    public Vector3 Position { get; private set; }
    public FireParticleKind Kind { get; }
    public float Size { get; private set; }
    public bool IsAlive { get; private set; } = true;

    public float Alpha => Kind switch
    {
        FireParticleKind.Ember => 1f - MathUtils.Clamp01(_age / _lifetime),
        FireParticleKind.Steam => JuiceConfig.SteamAlpha * (1f - MathUtils.Clamp01(_age / _lifetime)),
        FireParticleKind.Flame => 0.96f * (1f - MathUtils.Clamp01(_age / _lifetime) * MathUtils.Clamp01(_age / _lifetime)),
        // Swells in over its first tenth, so a puff never pops into the cloud, then fades out
        FireParticleKind.Miasma => ParticleConfig.MiasmaAlpha * MathUtils.Clamp01(_age / (0.1f * _lifetime))
                                   * (1f - MathUtils.Clamp01(_age / _lifetime)),
        // A mote fades in and out, so it never pops into the air or out of it
        FireParticleKind.Pollen or FireParticleKind.Dust or FireParticleKind.Ash =>
            ParticleConfig.SurfaceMoteAlpha * MathUtils.Clamp01(_age / (0.2f * _lifetime))
            * MathUtils.Clamp01((_lifetime - _age) / (0.3f * _lifetime)),
        FireParticleKind.Mist => ParticleConfig.FallMistAlpha * MathUtils.Clamp01(_age / (0.25f * _lifetime))
                                 * (1f - MathUtils.Clamp01(_age / _lifetime)),
        FireParticleKind.Cloud => JuiceConfig.AirJumpPoofAlpha
                                  * (1f - MathUtils.Clamp01(_age / _lifetime) * MathUtils.Clamp01(_age / _lifetime)),
        // Unseen while it waits its turn, then full until it fades over its last stretch
        FireParticleKind.Glint => _age < 0f ? 0f : JuiceConfig.PickupGlintAlpha
            * MathUtils.Clamp01((_lifetime - _age) / (JuiceConfig.PickupGlintFadeShare * _lifetime)),
        // Unseen while it waits its turn, quick to show, then fading over the rest of its climb
        FireParticleKind.Heal => _age < 0f ? 0f : MathUtils.Clamp01(_age / (ParticleConfig.HealPlusShowShare * _lifetime))
            * MathUtils.Clamp01((_lifetime - _age) / (ParticleConfig.HealPlusFadeShare * _lifetime)),
        // Swells in and out again, never popping
        FireParticleKind.HealGlow => ParticleConfig.HealGlowAlpha * MathF.Sin(MathF.PI * MathUtils.Clamp01(_age / _lifetime)),
        _ => 0.45f * (1f - MathUtils.Clamp01(_age / _lifetime)),
    };

    public (byte R, byte G, byte B) Color => _tint ?? Kind switch
    {
        FireParticleKind.Ember => EmberColor(_age / _lifetime),
        FireParticleKind.Steam => ((byte)236, (byte)238, (byte)242),
        FireParticleKind.Flame => ((byte)255, (byte)255, (byte)255),
        FireParticleKind.Miasma => ((byte)150, (byte)70, (byte)190),
        FireParticleKind.Pollen => ((byte)246, (byte)236, (byte)160),
        FireParticleKind.Dust => ((byte)200, (byte)172, (byte)124),
        FireParticleKind.Ash => ((byte)74, (byte)70, (byte)70),
        FireParticleKind.Cloud or FireParticleKind.Mist => ((byte)248, (byte)250, (byte)255),
        FireParticleKind.Glint => ((byte)255, (byte)238, (byte)170),
        // A plus is drawn in the shader's own three greens; this is their middle one
        FireParticleKind.Heal => ((byte)74, (byte)196, (byte)98),
        FireParticleKind.HealGlow => ((byte)120, (byte)236, (byte)140),
        _ => ((byte)110, (byte)110, (byte)115),
    };

    /// <summary>A <see cref="FireParticleKind.Glint"/>'s drawn frame by the share of its life gone
    /// (<see cref="GlintFrameAt"/>); 0 for every other kind.</summary>
    public int GlintFrame => Kind == FireParticleKind.Glint ? GlintFrameAt(_age / _lifetime) : 0;

    /// <summary>
    /// The frame a glint draws at <paramref name="progress"/> (the share of its life gone): 0 a dot, 1 a plus, 2 the
    /// plus without its center, each growing from the one before (<see cref="JuiceConfig.PickupGlintDotUntil"/>,
    /// <see cref="JuiceConfig.PickupGlintPlusUntil"/>). The one definition; the renderer passes the frame to the shader.
    /// </summary>
    public static int GlintFrameAt(float progress) =>
        progress < JuiceConfig.PickupGlintDotUntil ? 0 : progress < JuiceConfig.PickupGlintPlusUntil ? 1 : 2;

    /// <summary>Whether the kind is drawn as added light (an ember, a glint) rather than blended over what is
    /// behind it.</summary>
    public static bool IsAdditive(FireParticleKind kind) => kind is FireParticleKind.Ember or FireParticleKind.Glint;

    /// <summary>
    /// A pickup sparkle's star at <paramref name="position"/> in <paramref name="tint"/> (sRGB), which shows after
    /// <paramref name="delay"/> seconds, <paramref name="scale"/> times its size, life and climb (see
    /// <see cref="FireParticleKind.Glint"/>).
    /// </summary>
    public static FireParticle Glint(Vector3 position, (byte R, byte G, byte B) tint, float delay, Random random, float scale = 1f) =>
        new(position, FireParticleKind.Glint, random, scale) { _tint = tint, _age = -MathF.Max(0f, delay) };

    /// <summary>An ember of another light than fire's, in <paramref name="tint"/> (sRGB): it rises and rides the wind like
    /// one, <paramref name="scale"/> times its size, life and climb.</summary>
    public static FireParticle Fleck(Vector3 position, (byte R, byte G, byte B) tint, float scale, Random random) =>
        new(position, FireParticleKind.Ember, random, scale) { _tint = tint };

    /// <summary>A puff of stone dust in <paramref name="tint"/> (sRGB) that leaves <paramref name="position"/> at
    /// <paramref name="velocity"/> and spreads as it sinks: smoke that falls.</summary>
    public static FireParticle StoneDust(Vector3 position, Vector3 velocity, (byte R, byte G, byte B) tint, Random random) =>
        new(position, FireParticleKind.Smoke, random)
        {
            _tint = tint,
            _velocity = velocity,
            _lifetime = TowerSceneConfig.DustLifetime * (0.7f + 0.6f * random.NextSingle()),
            _grow = TowerSceneConfig.DustGrow,
            Size = TowerSceneConfig.DustSize * (0.5f + random.NextSingle()),
        };

    /// <summary>A heal aura's plus at <paramref name="position"/>, which shows after <paramref name="delay"/> seconds
    /// (see <see cref="FireParticleKind.Heal"/>).</summary>
    public static FireParticle Heal(Vector3 position, float delay, Random random) =>
        new(position, FireParticleKind.Heal, random) { _age = -MathF.Max(0f, delay) };

    // A per-particle color over the kind's own (a glint's item tint)
    private (byte R, byte G, byte B)? _tint;

    internal float FlamePhase => (_age + _swayPhase / MathF.Tau) % 1f;

    private Vector3 _velocity;
    private float _age;
    private float _lifetime;
    private float _grow;
    // How fast the velocity dies off, per second (only a cloud puff brakes; the rest fly at a constant speed)
    private float _drag;
    private readonly float _swayPhase;
    private float _swayAmp;

    /// <param name="position">Spawn point, in world blocks.</param>
    /// <param name="kind">Which kind it is.</param>
    /// <param name="random">Randomness source; <see cref="Random.Shared"/> when null.</param>
    /// <param name="scale">Shrinks (or grows) the whole particle: its size, growth, lifetime, speed and
    /// sway all scale by it, so a torch's flame (a small scale) is a short, tight flicker over its head
    /// and its smoke a thin wisp, where a campfire's (1) fill a firepit.</param>
    public FireParticle(Vector3 position, FireParticleKind kind, Random? random = null, float scale = 1f)
        : this(position, kind, random ?? Random.Shared)
    {
        if (scale == 1f) return;
        Size *= scale;
        _grow *= scale;
        _lifetime *= scale;
        _velocity *= scale;
        _swayAmp *= scale;
    }

    private FireParticle(Vector3 position, FireParticleKind kind, Random random)
    {
        var rng = random;
        Position = position;
        Kind = kind;
        if (kind == FireParticleKind.Ember)
        {
            _lifetime = ParticleConfig.FireEmberLifetime * (0.6f + 0.8f * rng.NextSingle());
            _velocity = new Vector3(
                (rng.NextSingle() * 2f - 1f) * 0.35f,
                ParticleConfig.FireEmberRise * (0.8f + 0.4f * rng.NextSingle()),
                (rng.NextSingle() * 2f - 1f) * 0.35f);
            Size = ParticleConfig.FireEmberSize * (0.7f + 0.6f * rng.NextSingle());
            _grow = 0f;
        }
        else if (kind == FireParticleKind.Flame)
        {
            _lifetime = ParticleConfig.FireFlameLifetime * (0.7f + 0.6f * rng.NextSingle());
            _velocity = new Vector3(
                (rng.NextSingle() * 2f - 1f) * 0.06f,
                ParticleConfig.FireFlameRise * (0.8f + 0.4f * rng.NextSingle()),
                (rng.NextSingle() * 2f - 1f) * 0.06f);
            Size = ParticleConfig.FireFlameSize * (0.75f + 0.5f * rng.NextSingle());
            // Shrinks to a fifth of its size over its life, so the tip tapers out
            _grow = -Size * 0.8f / _lifetime;
        }
        else if (kind == FireParticleKind.Steam)
        {
            _lifetime = JuiceConfig.SteamLifetime * (0.7f + 0.6f * rng.NextSingle());
            _velocity = new Vector3(
                (rng.NextSingle() * 2f - 1f) * 0.3f,
                JuiceConfig.SteamRise * (0.8f + 0.4f * rng.NextSingle()),
                (rng.NextSingle() * 2f - 1f) * 0.3f);
            Size = JuiceConfig.SteamSize * (0.8f + 0.4f * rng.NextSingle());
            _grow = JuiceConfig.SteamGrow;
        }
        else if (kind == FireParticleKind.Glint)
        {
            _lifetime = JuiceConfig.PickupGlintLifetime * (0.85f + 0.3f * rng.NextSingle());
            _velocity = new Vector3(0f, JuiceConfig.PickupGlintRise * (0.6f + 0.8f * rng.NextSingle()), 0f);
            Size = JuiceConfig.PickupGlintSize * (0.85f + 0.3f * rng.NextSingle());
            _grow = 0f;
        }
        else if (kind == FireParticleKind.Heal)
        {
            _lifetime = ParticleConfig.HealPlusLifetime * (0.8f + 0.4f * rng.NextSingle());
            _velocity = new Vector3(0f, ParticleConfig.HealPlusRise * (0.7f + 0.6f * rng.NextSingle()), 0f);
            Size = ParticleConfig.HealPlusSize * (0.8f + 0.4f * rng.NextSingle());
            _grow = 0f;
        }
        else if (kind == FireParticleKind.HealGlow)
        {
            _lifetime = ParticleConfig.HealGlowLifetime;
            _velocity = Vector3.Zero;
            Size = ParticleConfig.HealGlowSize;
            _grow = ParticleConfig.HealGlowGrow;
        }
        else if (kind == FireParticleKind.Miasma)
        {
            _lifetime = ParticleConfig.MiasmaLifetime * (0.7f + 0.6f * rng.NextSingle());
            _velocity = new Vector3(
                (rng.NextSingle() * 2f - 1f) * ParticleConfig.MiasmaDrift,
                ParticleConfig.MiasmaRise * (0.5f + rng.NextSingle()),
                (rng.NextSingle() * 2f - 1f) * ParticleConfig.MiasmaDrift);
            Size = ParticleConfig.MiasmaSize * (0.7f + 0.6f * rng.NextSingle());
            _grow = ParticleConfig.MiasmaGrow;
        }
        else if (kind == FireParticleKind.Mist)
        {
            _lifetime = ParticleConfig.FallMistLifetime * (0.7f + 0.6f * rng.NextSingle());
            _velocity = new Vector3(rng.NextSingle() * 2f - 1f, -(0.4f + rng.NextSingle()), rng.NextSingle() * 2f - 1f) * ParticleConfig.FallMistSpeed;
            Size = ParticleConfig.FallMistSize * (0.7f + 0.6f * rng.NextSingle());
            _grow = ParticleConfig.FallMistGrow;
        }
        else if (kind == FireParticleKind.Cloud)
        {
            _lifetime = JuiceConfig.AirJumpPoofLifetime * (0.8f + 0.4f * rng.NextSingle());
            var angle = rng.NextSingle() * MathF.Tau;
            var speed = JuiceConfig.AirJumpPoofMinSpeed
                        + (JuiceConfig.AirJumpPoofMaxSpeed - JuiceConfig.AirJumpPoofMinSpeed) * rng.NextSingle();
            _velocity = new Vector3(MathF.Cos(angle) * speed,
                (rng.NextSingle() * 2f - 1f) * JuiceConfig.AirJumpPoofLift * speed, MathF.Sin(angle) * speed);
            _drag = JuiceConfig.AirJumpPoofDrag;
            Size = JuiceConfig.AirJumpPoofSize * (0.8f + 0.4f * rng.NextSingle());
            // Shrinks to nothing over its life
            _grow = -Size / _lifetime;
        }
        else if (kind is FireParticleKind.Pollen or FireParticleKind.Dust or FireParticleKind.Ash)
        {
            _lifetime = ParticleConfig.SurfaceMoteLifetime * (0.6f + 0.8f * rng.NextSingle());
            var fall = kind == FireParticleKind.Ash ? -ParticleConfig.AshFall : 0f;
            _velocity = new Vector3(
                (rng.NextSingle() * 2f - 1f) * ParticleConfig.SurfaceMoteDrift,
                fall + (rng.NextSingle() * 2f - 1f) * ParticleConfig.SurfaceMoteDrift * 0.4f,
                (rng.NextSingle() * 2f - 1f) * ParticleConfig.SurfaceMoteDrift);
            Size = (kind == FireParticleKind.Ash ? ParticleConfig.AshSize : ParticleConfig.SurfaceMoteSize)
                   * (0.7f + 0.6f * rng.NextSingle());
            _grow = 0f;
        }
        else
        {
            _lifetime = ParticleConfig.FireSmokeLifetime * (0.7f + 0.6f * rng.NextSingle());
            _velocity = new Vector3(
                (rng.NextSingle() * 2f - 1f) * 0.2f,
                ParticleConfig.FireSmokeRise * (0.85f + 0.3f * rng.NextSingle()),
                (rng.NextSingle() * 2f - 1f) * 0.2f);
            Size = ParticleConfig.FireSmokeSize * (0.8f + 0.4f * rng.NextSingle());
            _grow = ParticleConfig.FireSmokeGrow;
        }
        _swayPhase = rng.NextSingle() * MathF.Tau;
        _swayAmp = kind switch
        {
            FireParticleKind.Ember => 0.35f,
            FireParticleKind.Flame => 0.5f,
            FireParticleKind.Cloud or FireParticleKind.Glint or FireParticleKind.HealGlow => 0f,
            FireParticleKind.Heal => ParticleConfig.HealPlusSway,
            _ => 0.15f,
        };
    }

    /// <summary>
    /// Advances the particle. <paramref name="wind"/> is the unit downwind direction
    /// (<see cref="Wind.Direction"/>); left at default the particle sways along X only, with no drift.
    /// </summary>
    public bool Update(float deltaTime, Vector2 wind = default)
    {
        if (!IsAlive) return false;
        if (deltaTime <= 0f) return true;
        _age += deltaTime;
        // A glint still waiting its turn holds still
        if (_age < 0f) return true;
        if (_age >= _lifetime)
        {
            IsAlive = false;
            return false;
        }
        if (_drag > 0f) _velocity *= MathF.Exp(-_drag * deltaTime);
        Position += _velocity * deltaTime;
        var sway = MathF.Sin(_age * 3f + _swayPhase) * _swayAmp * deltaTime;
        if (wind == default)
        {
            Position += new Vector3(sway, 0f, 0f);
        }
        else
        {
            // Sway across the wind and drift down it. Smoke and steam pick the drift up as they rise
            // clear of their source (full after half their life); embers are carried from the start.
            var drift = Kind switch
            {
                FireParticleKind.Ember => SkyConfig.WindEmberDrift,
                // Motes ride the wind from the start; dust is blown along faster than pollen hangs
                FireParticleKind.Pollen or FireParticleKind.Ash => ParticleConfig.SurfaceMoteWindDrift,
                FireParticleKind.Dust => ParticleConfig.DustWindDrift,
                // An aura stays round its body whatever the wind
                FireParticleKind.Glint or FireParticleKind.Heal or FireParticleKind.HealGlow => 0f,
                _ => SkyConfig.WindSmokeDrift * MathUtils.Clamp01(_age / (0.5f * _lifetime)),
            };
            Position += new Vector3(-wind.Y * sway + wind.X * drift * deltaTime, 0f,
                wind.X * sway + wind.Y * drift * deltaTime);
        }
        Size = MathF.Max(0f, Size + _grow * deltaTime);
        return true;
    }

    private static (byte R, byte G, byte B) EmberColor(float t) => t switch
    {
        < 0.4f => ((byte)255, (byte)180, (byte)60),
        < 0.75f => ((byte)255, (byte)110, (byte)25),
        _ => ((byte)200, (byte)40, (byte)10),
    };
}
