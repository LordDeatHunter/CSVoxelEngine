using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>The front of something creeping over the ground: a low puff of the spell's own strip.</summary>
internal sealed class CreepShape : ISpellShape
{
    public SpellBodyShape Shape => SpellBodyShape.Creep;

    public void Draw(in ShapeBody body, List<SpellSprite> into) =>
        into.Add(new SpellSprite(body.View.Position, body.View.Radius * 2f, body.View.Sprite, false, body.Now,
            body.StripTint, 0.85f));
}
