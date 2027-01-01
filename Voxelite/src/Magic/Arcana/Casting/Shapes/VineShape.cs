using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A stretch of vine: one quad lying on the ground and one standing low along it, so it reads from above
/// and from the side; it grows in from nothing and shrinks with the view's radius as it withers.</summary>
internal sealed class VineShape : ISpellShape
{
    private const float GrowSeconds = 0.18f;
    private const float Width = 0.95f;

    public SpellBodyShape Shape => SpellBodyShape.Vine;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var grown = MathUtils.Clamp01(body.Age / GrowSeconds);
        var half = body.View.Radius * grown;
        if (half <= 0.02f) return;
        var heading = body.Heading;
        var side = Vector3.Cross(heading, Vector3.UnitY);
        side = side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : Vector3.UnitX;
        // A withering vine thins as it shortens
        var width = System.MathF.Min(Width, half) * 0.5f;
        var frame = body.Unit() < 0.5f ? 0f : 0.5f;
        into.Add(new SpellSprite(body.View.Position, width * 2f, ShapeStrips.Vine, false, frame, body.Tint, 1f)
        {
            Axis = heading * half, Side = side * width,
        });
        into.Add(new SpellSprite(body.View.Position + Vector3.UnitY * (width * 0.6f), width * 1.3f, ShapeStrips.Vine, false,
            0.5f - frame, body.Tint, 1f) { Axis = heading * half });
    }
}
