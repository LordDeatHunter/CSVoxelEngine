using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A patch on the ground: a flat ragged disc in the spell's color with a few low tongues of the spell's own
/// strip standing on it (flames on burning ground, frost on ice), each at a place of its own.</summary>
internal sealed class PatchShape : ISpellShape
{
    private const float SpreadSeconds = 0.25f;
    private const int Tongues = 4;

    public SpellBodyShape Shape => SpellBodyShape.Patch;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var radius = body.View.Radius * MathUtils.Clamp01(body.Age / SpreadSeconds);
        if (radius <= 0.05f) return;
        var turn = body.Unit() * MathF.Tau;
        var axis = new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn));
        var side = new Vector3(-axis.Z, 0f, axis.X);
        into.Add(new SpellSprite(body.View.Position, radius * 2f, ShapeStrips.Patch, false, body.Now, body.Tint, 0.85f)
        {
            Axis = axis * radius, Side = side * radius,
        });
        for (var i = 0; i < Tongues; i++)
        {
            var around = (i + body.Unit(i + 1)) * MathF.Tau / Tongues;
            var away = radius * (0.25f + 0.5f * body.Unit(i + 11));
            var size = 0.55f + 0.25f * body.Unit(i + 21);
            into.Add(new SpellSprite(body.View.Position + new Vector3(MathF.Cos(around) * away, size * 0.45f, MathF.Sin(around) * away),
                size, body.View.Sprite, false, body.Now + i * 0.23f, body.StripTint, 0.9f));
        }
    }
}
