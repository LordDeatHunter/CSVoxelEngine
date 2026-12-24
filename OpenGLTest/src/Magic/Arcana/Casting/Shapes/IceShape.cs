using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A block of ice around a mob: three panes through its middle, one across each axis, half clear, so the
/// mob shows inside a crystal from every side.</summary>
internal sealed class IceShape : ISpellShape
{
    private const float FreezeSeconds = 0.15f;

    public SpellBodyShape Shape => SpellBodyShape.Ice;

    public bool Trails => false;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var half = body.View.Radius * MathUtils.Clamp01(0.4f + 0.6f * body.Age / FreezeSeconds);
        var at = body.View.Position;
        var size = half * 2f;
        into.Add(Pane(at, size, Vector3.UnitY * half, Vector3.UnitX * half, body));
        into.Add(Pane(at, size, Vector3.UnitY * half, Vector3.UnitZ * half, body));
        into.Add(Pane(at, size, Vector3.UnitZ * half, Vector3.UnitX * half, body));
    }

    private static SpellSprite Pane(Vector3 at, float size, Vector3 axis, Vector3 side, in ShapeBody body) =>
        new(at, size, ShapeStrips.Ice, false, 0f, body.Tint, 0.6f) { Axis = axis, Side = side };
}
