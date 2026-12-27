using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Particles.Sprites;

/// <summary>
/// The live sprite particles (<see cref="SpriteParticleKind"/>, named by their file) and the ones an effect holds up for
/// the current frame only (<see cref="Show"/>). At most <see cref="ParticleConfig.SpriteParticleMax"/> live at once, the
/// oldest giving way, and <see cref="ParticleConfig.SpriteParticleHeldMax"/> held. GL-free: the renderer draws
/// <see cref="Sprites"/>. Cosmetic: never updated or fed on a headless server. Main thread only.
/// </summary>
public sealed class SpriteParticleSystem
{
    private readonly ParticleRing<SpriteParticle> _live = new(ParticleConfig.SpriteParticleMax);
    private readonly List<SpellSprite> _held = [];
    private readonly List<SpellSprite> _drawn = [];

    /// <summary>How bright a matter particle (<see cref="SpriteParticleKind.Lit"/>) at a point is drawn, 0..1; full when null.</summary>
    internal Func<Vector3, float>? BrightnessAt { get; init; }

    /// <summary>The live particles, oldest first.</summary>
    public IReadOnlyList<SpriteParticle> Particles => _live;

    /// <summary>How many sprites are held up right now.</summary>
    internal int HeldCount => _held.Count;

    /// <summary>Moves every particle on and lets go of what was held up; the effects put up this frame's after it.</summary>
    public void Update(float deltaTime, Vector2 wind = default)
    {
        _held.Clear();
        for (var i = _live.Count - 1; i >= 0; i--)
            if (!_live[i].Update(deltaTime, wind)) _live.RemoveAt(i);
    }

    /// <summary><paramref name="count"/> particles of <paramref name="kind"/> scattered <paramref name="spread"/> blocks
    /// across round <paramref name="origin"/>, each leaving at up to the kind's own speed; <paramref name="size"/> and
    /// <paramref name="opacity"/> are shares of the kind's.</summary>
    public void Puff(string kind, Vector3 origin, int count, float spread, Vector3? tint = null, Random? random = null,
        float size = 1f, float opacity = 1f)
    {
        random ??= Random.Shared;
        var look = SpriteParticleRegistry.Require(kind);
        for (var i = 0; i < count; i++)
            Add(new SpriteParticle(look, origin + InBall(random) * (spread * 0.5f), InBall(random) * look.Speed,
                TintOf(look, origin, tint, random), random) { Size = size, Opacity = opacity });
    }

    /// <summary>One particle of <paramref name="kind"/> leaving <paramref name="position"/> at <paramref name="velocity"/>;
    /// <paramref name="size"/> and <paramref name="opacity"/> are shares of the kind's.</summary>
    public void Throw(string kind, Vector3 position, Vector3 velocity, Vector3? tint = null, Random? random = null,
        float size = 1f, float opacity = 1f)
    {
        random ??= Random.Shared;
        var look = SpriteParticleRegistry.Require(kind);
        Add(new SpriteParticle(look, position, velocity, TintOf(look, position, tint, random), random)
        {
            Size = size, Opacity = opacity,
        });
    }

    /// <summary>One particle of <paramref name="kind"/> lying in the plane of <paramref name="up"/> (its frame's top) and
    /// <paramref name="right"/>, unit vectors at right angles, moving at <paramref name="velocity"/>; <paramref name="size"/>
    /// and <paramref name="opacity"/> are shares of the kind's.</summary>
    public void Lay(string kind, Vector3 center, Vector3 up, Vector3 right, Vector3 velocity = default, Vector3? tint = null,
        Random? random = null, float size = 1f, float opacity = 1f)
    {
        random ??= Random.Shared;
        var look = SpriteParticleRegistry.Require(kind);
        var half = look.Blocks * size * 0.5f;
        Add(new SpriteParticle(look, center, velocity, TintOf(look, center, tint, random), random)
        {
            Plane = (up * half, right * half), Size = size, Opacity = opacity,
        });
    }

    /// <summary>One particle of <paramref name="kind"/> flying along <paramref name="path"/> over its life;
    /// <paramref name="size"/> is a share of the kind's.</summary>
    public void Draw(string kind, SpiralPath path, Random? random = null, Vector3? tint = null, float size = 1f)
    {
        random ??= Random.Shared;
        var look = SpriteParticleRegistry.Require(kind);
        Add(new SpriteParticle(look, path.At(0f), Vector3.Zero, TintOf(look, path.At(0f), tint, random), random, path) { Size = size });
    }

    /// <summary>
    /// Holds up one frame of <paramref name="kind"/>'s strip until the next <see cref="Update"/>:
    /// <paramref name="frame"/> counted from 0, at <paramref name="alpha"/> of the kind's opacity. It faces the camera; with an
    /// <paramref name="up"/> it turns about that axis, and with a <paramref name="right"/> as well it is fixed in the world.
    /// </summary>
    public void Show(string kind, Vector3 center, int frame, float alpha, Vector3 up = default, Vector3 right = default)
    {
        if (alpha <= 0.01f || _held.Count >= ParticleConfig.SpriteParticleHeldMax) return;
        var look = SpriteParticleRegistry.Require(kind);
        frame = MathUtils.Mod(frame, look.Frames);
        var half = look.Blocks * 0.5f;
        _held.Add(new SpellSprite(center, look.Blocks, look.Id, false,
            (frame + 0.5f) * (look.Loops ? look.LoopSecondsPerFrame : 1f / look.Frames),
            look.Tints[0] * Brightness(look, center), MathUtils.Clamp01(alpha) * look.Alpha)
        {
            Axis = up * half,
            Side = right * half,
        });
    }

    /// <summary>Everything to draw this frame: the held sprites, then the live particles.</summary>
    internal IReadOnlyList<SpellSprite> Sprites()
    {
        _drawn.Clear();
        _drawn.AddRange(_held);
        for (var i = 0; i < _live.Count; i++) _drawn.Add(_live[i].ToSprite());
        return _drawn;
    }

    private void Add(SpriteParticle particle)
    {
        if (_live.Count >= ParticleConfig.SpriteParticleMax) _live.RemoveAt(0);
        _live.Add(particle);
    }

    private Vector3 TintOf(SpriteParticleKind kind, Vector3 at, Vector3? tint, Random random) =>
        kind.Tints[random.Next(kind.Tints.Length)] * (tint ?? Vector3.One) * Brightness(kind, at);

    private float Brightness(SpriteParticleKind kind, Vector3 at) => kind.Lit ? BrightnessAt?.Invoke(at) ?? 1f : 1f;

    // A random point of the unit ball
    private static Vector3 InBall(Random random)
    {
        while (true)
        {
            var point = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * 2f - Vector3.One;
            if (point.LengthSquared() <= 1f) return point;
        }
    }
}
