using System;
using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A glow mote: one small sprite of its strip, breathing in size; its light is added to the point lights
/// where frames are drawn (<see cref="Particles.AmbientEffects"/>).</summary>
internal sealed class MoteShape : ISpellShape
{
    public SpellBodyShape Shape => SpellBodyShape.Mote;

    public bool Trails => false;

    public void Draw(in ShapeBody shaped, List<SpellSprite> into)
    {
        var (body, now) = (shaped.View, shaped.Now);
        var breath = 1f + 0.2f * MathF.Sin(now * 6f + ShapeMath.Phase(body.Id));
        into.Add(new SpellSprite(body.Position, body.Radius * 2f * breath, body.Sprite, false, now,
            shaped.StripTint, 0.95f));
    }
}
