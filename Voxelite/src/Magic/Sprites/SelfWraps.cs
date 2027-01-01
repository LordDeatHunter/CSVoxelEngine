using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// The wraps of self casts playing right now (GL-free, main thread, cosmetic): each a strip of the heart's sprite
/// that winds up around a player's body from the feet, two turns over <see cref="SelfCastConfig.WrapSeconds"/>,
/// following the body as it moves (<see cref="Locate"/>). Seen alike by everyone; for the viewer's own body in first
/// person the low part of the spiral is drawn and, above the chest, only the pieces that pass beside the view, so a
/// few cross the screen's lower corners and none ever covers the aim.
/// </summary>
public sealed class SelfWraps
{
    private readonly List<(int Player, Vector3 Feet, byte Sprite, Vector3 Tint, int Strength, float Age)> _live = [];

    /// <summary>How many are playing.</summary>
    public int Count => _live.Count;

    /// <summary>Where the player <c>id</c>'s feet are now and, for the viewer's own body in first person, which way
    /// it faces (null for any other view); null when it is not in view (the wrap then stays where it began).</summary>
    public Func<int, (Vector3 Feet, Vector3? Facing)?>? Locate { get; set; }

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
            var facing = at?.Facing;
            var count = SelfCastConfig.WrapSprites + SelfCastConfig.WrapSpritesPerStrength * (strength - 1);
            var t = age / SelfCastConfig.WrapSeconds;
            for (var i = 0; i < count; i++)
                if (Piece(feet, i, count, t, facing) is var (position, alpha) && alpha > 0.02f)
                    sprites.Add(new SpellSprite(position, 0.42f, sprite, false, age + i * 0.05f, tint, alpha));
        }
    }

    /// <summary>
    /// Where the <paramref name="index"/>th of <paramref name="count"/> pieces of a wrap around the feet at
    /// <paramref name="feet"/> is at progress <paramref name="t"/> (0..1), and how opaque: the strip climbs from the
    /// feet to the head as it plays, its pieces trailing below its front, fading in at the start and out at the end;
    /// seen in first person facing <paramref name="facing"/>, a piece above the chest shows only beside the view and
    /// under the eye (else alpha 0).
    /// </summary>
    public static (Vector3 Position, float Alpha) Piece(Vector3 feet, int index, int count, float t, Vector3? facing)
    {
        t = MathUtils.Clamp01(t);
        var share = count <= 1 ? 0f : index / (float)(count - 1);
        // The front climbs to a little over the head; each piece follows it, the last ones lowest
        var climb = MathUtils.EaseOutCubic(t) * 2.1f;
        var height = climb - share * 1.2f;
        if (height < 0f || height > 2.05f) return (feet, 0f);
        var angle = height * MathF.PI * 2f + t * 3f;
        var around = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        if (facing is { } look && height > SelfCastConfig.WrapFirstPersonChest && !BesideTheView(around, look, height))
            return (feet, 0f);
        var radius = SelfCastConfig.WrapRadius * (1f - 0.25f * MathUtils.Clamp01(height - 1.6f));
        var position = feet + around * radius + Vector3.UnitY * height;
        var fade = MathF.Min(MathUtils.Clamp01(t * 6f), MathUtils.Clamp01((1f - t) * 4f));
        return (position, fade * (1f - 0.5f * share));
    }

    // A piece above the chest of the viewer's own body: under the eye and to one side of the facing, never ahead
    private static bool BesideTheView(Vector3 around, Vector3 facing, float height)
    {
        if (height > SelfCastConfig.WrapFirstPersonTop) return false;
        var flat = new Vector3(facing.X, 0f, facing.Z);
        if (flat.LengthSquared() < 1e-6f) return false;
        var cos = Vector3.Dot(around, Vector3.Normalize(flat));
        return cos is < SelfCastConfig.WrapAimClearCos and > SelfCastConfig.WrapSideCos;
    }
}
