using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A singularity: its dark core, and motes of its strip spiraling in from
/// <see cref="FieldFormsConfig.SingularityMoteReach"/> core radii, shrinking as they fall in. Reads as a vortex from
/// every side, since the spiral is tilted.</summary>
internal sealed class SingularityShape : ISpellShape
{
    public SpellBodyShape Shape => SpellBodyShape.Singularity;

    public bool Trails => false;

    public void Draw(in ShapeBody shaped, List<SpellSprite> into)
    {
        var (body, now) = (shaped.View, shaped.Now);
        var tint = shaped.StripTint;
        into.Add(new SpellSprite(body.Position, body.Radius * 2f, body.Sprite, false, now, tint, 1f));
        var phase = ShapeMath.Phase(body.Id);
        var count = FieldFormsConfig.SingularityMotes;
        for (var i = 0; i < count; i++)
        {
            var t = (now * 0.7f + i / (float)count) % 1f;
            var reach = body.Radius * FieldFormsConfig.SingularityMoteReach * (1f - t) + body.Radius * 0.6f;
            var angle = phase + i * 2.39996f + t * 5f + now * 1.5f;
            var offset = new Vector3(MathF.Cos(angle), MathF.Sin(angle * 1.3f) * 0.35f, MathF.Sin(angle)) * reach;
            into.Add(new SpellSprite(body.Position + offset, body.Radius * (0.35f + 0.45f * (1f - t)), body.Sprite, false,
                now + i * 0.13f, tint, 0.55f + 0.45f * t));
        }
    }
}
