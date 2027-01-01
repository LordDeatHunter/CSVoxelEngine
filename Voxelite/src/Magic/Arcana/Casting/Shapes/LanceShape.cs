using System;
using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A lance: one long thin streak, point first, trailing behind the body's place.</summary>
internal sealed class LanceShape : ISpellShape
{
    private const float HalfLength = 1.9f;
    private const float MinWidth = 0.6f;
    private const float TrailShare = 0.7f;
    private const float TrailWidth = 0.3f;

    public SpellBodyShape Shape => SpellBodyShape.Lance;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var heading = body.Heading;
        // It leaves the staff as a point and reaches its length in its first moments, so it never starts behind the tip
        var half = MathF.Min(HalfLength, 0.2f + body.Age * FormFlightConfig.LanceSpeed * 0.5f);
        var center = body.View.Position - heading * (half * 0.85f);
        into.Add(new SpellSprite(center, MathF.Max(MinWidth, body.View.Radius * 2.4f), ShapeStrips.Lance, false, body.Now,
            body.Tint, 1f) { Axis = heading * half });
        // A short torn thread behind it, so its line reads at a distance; it grows in with the lance
        var trail = half * TrailShare;
        into.Add(new SpellSprite(center - heading * (half + trail), TrailWidth, ShapeStrips.Thread, false, body.Now,
            body.Tint, 1f) { Axis = heading * trail });
    }
}
