using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// The landing sprites playing right now (GL-free, main thread, cosmetic): each a one-shot impact strip where a
/// circle's spell landed, aged every frame and dropped after <see cref="LifeSeconds"/>, by when every strip is over.
/// </summary>
public sealed class SpellImpacts
{
    /// <summary>How long an entry is kept: longer than the longest impact strip.</summary>
    public const float LifeSeconds = 1.2f;

    private readonly List<(Vector3 At, byte Sprite, float Size, Vector3 Tint, float Age)> _live = [];

    /// <summary>How many are playing.</summary>
    public int Count => _live.Count;

    /// <summary>Starts the impact strip of <paramref name="sprite"/> at <paramref name="at"/>, <paramref name="size"/> blocks across.</summary>
    public void Add(Vector3 at, byte sprite, float size, Vector3 tintSrgb)
    {
        if (sprite == 0) return;
        if (_live.Count >= CircleCastConfig.MaxImpactSprites) _live.RemoveAt(0);
        _live.Add((at, sprite, size, tintSrgb, 0f));
    }

    public void Update(float deltaTime)
    {
        for (var i = _live.Count - 1; i >= 0; i--)
        {
            var entry = _live[i];
            entry.Age += deltaTime;
            if (entry.Age >= LifeSeconds) _live.RemoveAt(i);
            else _live[i] = entry;
        }
    }

    /// <summary>Adds this frame's sprites.</summary>
    public void AppendTo(List<SpellSprite> sprites)
    {
        foreach (var (at, sprite, size, tint, age) in _live)
            sprites.Add(new SpellSprite(at, size, sprite, true, age, tint, 1f));
    }
}
