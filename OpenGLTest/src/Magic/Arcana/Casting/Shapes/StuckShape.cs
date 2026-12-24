using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>The shards stuck in a mob: three darts around its body, points in, each at an angle of the body's own.</summary>
internal sealed class StuckShape : ISpellShape
{
    private const int Shards = 3;
    private const float HalfLength = 0.3f;
    private const float Width = 0.28f;

    public SpellBodyShape Shape => SpellBodyShape.Stuck;

    public bool Trails => false;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        for (var i = 0; i < Shards; i++)
        {
            var around = (i + body.Unit(i)) * MathF.Tau / Shards;
            var out_ = Vector3.Normalize(new Vector3(MathF.Cos(around), 0.35f + 0.5f * body.Unit(i + 7), MathF.Sin(around)));
            // The point is in the body, the tail sticks out
            into.Add(new SpellSprite(body.View.Position + out_ * (body.View.Radius * 0.75f + HalfLength * 0.5f), Width,
                ShapeStrips.Shard, false, 0f, body.Tint, 1f) { Axis = -out_ * HalfLength });
        }
    }
}
