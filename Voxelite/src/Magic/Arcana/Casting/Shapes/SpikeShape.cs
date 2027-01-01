using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>An ice spike: it shoots out of the ground to its height in a blink and stands, a tall narrow point that
/// turns about its own axis to face the eye.</summary>
internal sealed class SpikeShape : ISpellShape
{
    private const float RiseSeconds = 0.1f;

    public SpellBodyShape Shape => SpellBodyShape.Spike;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var rise = MathUtils.Clamp01(body.Age / RiseSeconds);
        var half = body.View.Radius * (1f - (1f - rise) * (1f - rise));
        if (half <= 0.01f) return;
        var lean = body.Heading * (half * 0.25f);
        into.Add(new SpellSprite(body.View.Position + Vector3.UnitY * half + lean * 0.5f, half * 0.95f, ShapeStrips.Spike,
            false, 0f, body.Tint, 1f) { Axis = Vector3.UnitY * half + lean });
    }
}
