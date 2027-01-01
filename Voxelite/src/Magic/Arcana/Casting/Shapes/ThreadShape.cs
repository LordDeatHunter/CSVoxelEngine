using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A thread of life: a thin wavering streak flying toward the caster, a bead at its head.</summary>
internal sealed class ThreadShape : ISpellShape
{
    private const float HalfLength = 0.8f;

    public SpellBodyShape Shape => SpellBodyShape.Thread;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var heading = body.Heading;
        into.Add(new SpellSprite(body.View.Position - heading * HalfLength, 0.26f, ShapeStrips.Thread, false, body.Now,
            body.Tint, 1f) { Axis = heading * HalfLength });
        into.Add(new SpellSprite(body.View.Position, 0.2f, ShapeStrips.Orb, false, body.Now, body.Tint, 1f));
    }
}
