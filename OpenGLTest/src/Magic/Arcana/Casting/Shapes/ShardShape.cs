using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A shard: a small dart, point first along its heading, in flight or stuck in a wall.</summary>
internal sealed class ShardShape : ISpellShape
{
    private const float HalfLength = 0.34f;
    private const float Width = 0.3f;

    public SpellBodyShape Shape => SpellBodyShape.Shard;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var heading = body.Heading;
        into.Add(new SpellSprite(body.View.Position - heading * (HalfLength * 0.6f), Width, ShapeStrips.Shard, false, 0f,
            body.Tint, 1f) { Axis = heading * HalfLength });
    }
}
