using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A gravity slam: a ring of its strip's glyphs lying flat on the ground at its radius, with an inner ring
/// turning the other way, so from the side it reads as a band of down-pointing marks and from above as a circle.</summary>
internal sealed class SlamShape : ISpellShape
{
    public SpellBodyShape Shape => SpellBodyShape.Slam;

    public bool Trails => false;

    public void Draw(in ShapeBody shaped, List<SpellSprite> into)
    {
        var (body, now) = (shaped.View, shaped.Now);
        var tint = shaped.StripTint;
        var count = FieldFormsConfig.SlamGlyphs;
        var lift = Vector3.UnitY * 0.35f;
        for (var i = 0; i < count; i++)
        {
            var angle = now * 0.6f + MathF.Tau * i / count;
            var at = body.Position + lift + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * body.Radius;
            into.Add(new SpellSprite(at, MathF.Max(0.5f, body.Radius * 0.4f), body.Sprite, false, now + i * 0.07f, tint, 1f));
        }
        var inner = count / 2;
        for (var i = 0; i < inner; i++)
        {
            var angle = -now * 0.9f + MathF.Tau * i / inner;
            var at = body.Position + lift + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (body.Radius * 0.5f);
            into.Add(new SpellSprite(at, MathF.Max(0.35f, body.Radius * 0.28f), body.Sprite, false, now + i * 0.11f, tint, 0.7f));
        }
    }
}
