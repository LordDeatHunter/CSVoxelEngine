using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A hanging cloud: a handful of large puffs of the spell's own strip that drift slowly round its middle.</summary>
internal sealed class CloudShape : ISpellShape
{
    private const float SwellSeconds = 0.4f;
    private const int Puffs = 7;

    public SpellBodyShape Shape => SpellBodyShape.Cloud;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var radius = body.View.Radius * MathUtils.Clamp01(body.Age / SwellSeconds);
        if (radius <= 0.05f) return;
        for (var i = 0; i < Puffs; i++)
        {
            var around = (i + body.Unit(i)) * MathF.Tau / Puffs + body.Now * (0.25f + 0.2f * body.Unit(i + 5));
            var away = radius * (0.15f + 0.55f * body.Unit(i + 9));
            var height = radius * (body.Unit(i + 13) - 0.5f) * 0.7f;
            into.Add(new SpellSprite(body.View.Position + new Vector3(MathF.Cos(around) * away, height, MathF.Sin(around) * away),
                radius * (0.8f + 0.4f * body.Unit(i + 17)), body.View.Sprite, false, body.Now + i * 0.31f, body.StripTint, 0.7f));
        }
    }
}
