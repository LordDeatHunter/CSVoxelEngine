using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A soul spirit: its sprite bobbing gently, with fading wisps behind the way it moves.</summary>
internal sealed class SpiritShape : ISpellBodyShape
{
    public SpellBodyShape Shape => SpellBodyShape.Spirit;

    public bool Trails => true;

    public void Draw(in SpellBodyView body, float now, List<SpellSprite> into)
    {
        var tint = SpellLook.TintOf(body.Sprite, body.ColorSrgb);
        var phase = ShapeMath.Phase(body.Id);
        var head = body.Position + Vector3.UnitY * (MathF.Sin(now * 3f + phase) * 0.08f);
        var back = body.Velocity.LengthSquared() > 0.25f ? -Vector3.Normalize(body.Velocity) : -Vector3.UnitY;
        for (var k = FieldFormsConfig.SpiritWisps; k >= 1; k--)
        {
            var at = head + back * (body.Radius * 0.9f * k) + Vector3.UnitY * (MathF.Sin(now * 5f + k) * 0.05f);
            into.Add(new SpellSprite(at, body.Radius * (1.4f - 0.3f * k), body.Sprite, false, now + k * 0.2f, tint,
                0.6f - 0.15f * k));
        }
        into.Add(new SpellSprite(head, body.Radius * 2f, body.Sprite, false, now, tint, 1f));
    }
}
