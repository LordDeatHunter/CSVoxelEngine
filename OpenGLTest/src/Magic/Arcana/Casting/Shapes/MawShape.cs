using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A hunger maw: its mouth, and a tail of shrinking segments behind it that wriggles from side to side, so it
/// reads as something that hunts rather than a ball that flies.</summary>
internal sealed class MawShape : ISpellBodyShape
{
    public SpellBodyShape Shape => SpellBodyShape.Maw;

    public bool Trails => true;

    public void Draw(in SpellBodyView body, float now, List<SpellSprite> into)
    {
        var tint = SpellLook.TintOf(body.Sprite, body.ColorSrgb);
        var back = body.Velocity.LengthSquared() > 1e-4f ? -Vector3.Normalize(body.Velocity) : Vector3.UnitY;
        var (u, _) = ShapeMath.Across(back);
        var phase = ShapeMath.Phase(body.Id);
        for (var k = FieldFormsConfig.MawTail; k >= 1; k--)
        {
            var share = 1f - k / (FieldFormsConfig.MawTail + 1f);
            var at = body.Position + back * (body.Radius * 1.2f * k) + u * (MathF.Sin(now * 9f + phase + k) * body.Radius * 0.35f);
            into.Add(new SpellSprite(at, body.Radius * 2f * share, body.Sprite, false, now + k * 0.1f, tint, 0.85f));
        }
        into.Add(new SpellSprite(body.Position, body.Radius * 2.3f, body.Sprite, false, now, tint, 1f));
    }
}
