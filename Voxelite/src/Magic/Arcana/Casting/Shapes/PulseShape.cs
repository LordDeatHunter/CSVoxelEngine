using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>An echo pulse: a hoop of glints of its strip square to its flight, its radius the view's, turning as it
/// goes; seen from the caster it is an opening ring, from the side a growing bar.</summary>
internal sealed class PulseShape : ISpellShape
{
    public SpellBodyShape Shape => SpellBodyShape.Pulse;

    public bool Trails => false;

    public void Draw(in ShapeBody shaped, List<SpellSprite> into)
    {
        var (body, now) = (shaped.View, shaped.Now);
        var tint = shaped.StripTint;
        var (u, v) = ShapeMath.Across(body.Velocity);
        var count = FieldFormsConfig.PulseGlints;
        var size = MathF.Max(0.35f, body.Radius * 0.42f);
        for (var i = 0; i < count; i++)
        {
            var angle = now * 1.2f + MathF.Tau * i / count;
            var at = body.Position + (u * MathF.Cos(angle) + v * MathF.Sin(angle)) * body.Radius;
            into.Add(new SpellSprite(at, size, body.Sprite, false, now + i * 0.04f, tint, 0.9f));
        }
    }
}
