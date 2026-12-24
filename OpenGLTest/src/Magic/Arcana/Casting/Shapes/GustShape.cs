using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A crescent of wind: one arc standing broadside to its flight and one lying flat, bulging the way it
/// flies, so it reads as a sweeping front from the caster's eye, from the side and from above. It thins out as it
/// widens.</summary>
internal sealed class GustShape : ISpellShape
{
    public SpellBodyShape Shape => SpellBodyShape.Gust;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var heading = body.Heading;
        heading.BillboardBasis(out var right, out var up);
        var radius = body.View.Radius;
        var alpha = MathUtils.Clamp01(1.15f - radius * 0.22f);
        if (alpha <= 0.02f) return;
        into.Add(new SpellSprite(body.View.Position, radius * 2f, ShapeStrips.Gust, false, body.Now, body.Tint, alpha)
        {
            Axis = up * (radius * 0.55f), Side = right * radius,
        });
        into.Add(new SpellSprite(body.View.Position, radius * 2f, ShapeStrips.Gust, false, body.Now + 0.1f, body.Tint, alpha)
        {
            Axis = heading * (radius * 0.5f), Side = right * radius,
        });
    }
}
