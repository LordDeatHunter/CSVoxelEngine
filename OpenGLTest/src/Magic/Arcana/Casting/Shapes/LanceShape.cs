using System;
using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A lance: one long thin streak, point first, trailing behind the body's place.</summary>
internal sealed class LanceShape : ISpellShape
{
    private const float HalfLength = 1.9f;

    public SpellBodyShape Shape => SpellBodyShape.Lance;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var heading = body.Heading;
        // It leaves the staff as a point and reaches its length in its first moments, so it never starts behind the tip
        var half = MathF.Min(HalfLength, 0.2f + body.Age * FormFlightConfig.LanceSpeed * 0.5f);
        into.Add(new SpellSprite(body.View.Position - heading * (half * 0.85f), MathF.Max(0.3f, body.View.Radius * 1.6f),
            ShapeStrips.Lance, false, body.Now, body.Tint, 1f) { Axis = heading * half });
    }
}
