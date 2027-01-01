using System;
using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A shard: a small dart, point first along its heading, in flight or stuck in a wall.</summary>
internal sealed class ShardShape : ISpellShape
{
    private const float HalfLength = 0.42f;
    private const float Width = 0.5f;
    // A short hard thread behind a flying shard, so a volley reads as streaks at a distance; it grows in over the
    // first stretch of flight, so it never reaches back past the staff
    private const float TrailBlocks = 0.8f;
    private const float TrailWidth = 0.22f;

    public SpellBodyShape Shape => SpellBodyShape.Shard;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var heading = body.Heading;
        var center = body.View.Position - heading * (HalfLength * 0.6f);
        into.Add(new SpellSprite(center, Width, ShapeStrips.Shard, false, 0f, body.Tint, 1f) { Axis = heading * HalfLength });
        if (body.View.Velocity.LengthSquared() < 4f) return;
        var trail = MathF.Min(TrailBlocks, body.Age * body.View.Velocity.Length() * 0.5f);
        into.Add(new SpellSprite(center - heading * (HalfLength + trail), TrailWidth, ShapeStrips.Thread, false, body.Now,
            body.Tint, 1f) { Axis = heading * trail });
    }
}
