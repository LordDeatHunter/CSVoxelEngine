using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// The wraps of self casts playing right now (GL-free, main thread, cosmetic): each a strip of the heart's sprite
/// that winds up around a player's body from the feet, two turns over <see cref="SelfCastConfig.WrapSeconds"/>,
/// following the body as it moves (<see cref="Locate"/>). Seen alike by everyone; for the viewer's own body in first
/// person only the low part of the spiral, out from the view's middle, is drawn, so it never fills the screen.
/// </summary>
public sealed class SelfWraps
{
    private readonly List<(int Player, Vector3 Feet, byte Sprite, Vector3 Tint, int Strength, float Age)> _live = [];

    /// <summary>How many are playing.</summary>
    public int Count => _live.Count;

    /// <summary>Where the player <c>id</c>'s feet are now, and whether that is the viewer's own body in first person;
    /// null when it is not in view (the wrap then stays where it began).</summary>
    public Func<int, (Vector3 Feet, bool FirstPerson)?>? Locate { get; set; }

    /// <summary>Starts a wrap around the player <paramref name="playerId"/>, whose feet were at
    /// <paramref name="feet"/>.</summary>
    public void Add(int playerId, Vector3 feet, byte sprite, Vector3 tintSrgb, int strength)
    {
        if (sprite == 0) return;
        _live.RemoveAll(w => w.Player == playerId);
        _live.Add((playerId, feet, sprite, tintSrgb, Math.Clamp(strength, 1, 4), 0f));
    }

    public void Update(float deltaTime)
    {
        for (var i = _live.Count - 1; i >= 0; i--)
        {
            var entry = _live[i];
            entry.Age += deltaTime;
            if (entry.Age >= SelfCastConfig.WrapSeconds) _live.RemoveAt(i);
            else _live[i] = entry;
        }
    }

    /// <summary>Adds this frame's sprites.</summary>
    public void AppendTo(List<SpellSprite> sprites)
    {
        foreach (var (player, start, sprite, tint, strength, age) in _live)
        {
            var at = Locate?.Invoke(player);
            var feet = at?.Feet ?? start;
            var firstPerson = at?.FirstPerson ?? false;
            var count = SelfCastConfig.WrapSprites + SelfCastConfig.WrapSpritesPerStrength * (strength - 1);
            var t = age / SelfCastConfig.WrapSeconds;
            for (var i = 0; i < count; i++)
                if (Piece(feet, i, count, t, firstPerson) is var (position, alpha) && alpha > 0.02f)
                    sprites.Add(new SpellSprite(position, 0.42f, sprite, false, age + i * 0.05f, tint, alpha));
        }
    }

    /// <summary>
    /// Where the <paramref name="index"/>th of <paramref name="count"/> pieces of a wrap around the feet at
    /// <paramref name="feet"/> is at progress <paramref name="t"/> (0..1), and how opaque: the strip climbs from the
    /// feet to the head as it plays, its pieces trailing below its front, fading in at the start and out at the end;
    /// in <paramref name="firstPerson"/> the pieces above the chest are left out (alpha 0).
    /// </summary>
    public static (Vector3 Position, float Alpha) Piece(Vector3 feet, int index, int count, float t, bool firstPerson)
    {
        t = MathUtils.Clamp01(t);
        var share = count <= 1 ? 0f : index / (float)(count - 1);
        // The front climbs to a little over the head; each piece follows it, the last ones lowest
        var climb = MathUtils.EaseOutCubic(t) * 2.1f;
        var height = climb - share * 1.2f;
        if (height < 0f || height > 2.05f) return (feet, 0f);
        if (firstPerson && height > 1.0f) return (feet, 0f);
        var angle = height * MathF.PI * 2f + t * 3f;
        var radius = SelfCastConfig.WrapRadius * (1f - 0.25f * MathUtils.Clamp01(height - 1.6f));
        var position = feet + new Vector3(MathF.Cos(angle) * radius, height, MathF.Sin(angle) * radius);
        var fade = MathF.Min(MathUtils.Clamp01(t * 6f), MathUtils.Clamp01((1f - t) * 4f));
        return (position, fade * (1f - 0.5f * share));
    }
}
