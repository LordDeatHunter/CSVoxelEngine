using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A time bubble: a clear dome of faint glints of its strip standing on its position, the radius its size,
/// in rings that turn slowly the opposite way to each other, and one glint at its crown.</summary>
internal sealed class BubbleShape : ISpellShape
{
    public SpellBodyShape Shape => SpellBodyShape.Bubble;

    public bool Trails => false;

    public void Draw(in ShapeBody shaped, List<SpellSprite> into)
    {
        var (body, now) = (shaped.View, shaped.Now);
        var tint = shaped.StripTint;
        var rings = FieldFormsConfig.BubbleRings;
        var size = MathF.Max(0.35f, body.Radius * 0.26f);
        for (var ring = 0; ring <= rings; ring++)
        {
            var elevation = ring / (float)(rings + 1) * MathF.PI * 0.5f;
            var flat = MathF.Cos(elevation);
            var count = Math.Max(4, (int)MathF.Round(FieldFormsConfig.BubbleGlintsPerRing * flat));
            var spin = now * (ring % 2 == 0 ? 0.25f : -0.25f);
            for (var i = 0; i < count; i++)
            {
                var angle = spin + MathF.Tau * i / count;
                var at = body.Position + new Vector3(MathF.Cos(angle) * flat, MathF.Sin(elevation), MathF.Sin(angle) * flat) * body.Radius;
                into.Add(new SpellSprite(at, size, body.Sprite, false, now + i * 0.21f, tint, 0.5f));
            }
        }
        into.Add(new SpellSprite(body.Position + Vector3.UnitY * body.Radius, size * 1.4f, body.Sprite, false, now, tint, 0.8f));
    }
}
