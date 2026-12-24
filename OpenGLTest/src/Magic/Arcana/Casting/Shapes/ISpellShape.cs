using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>
/// How one <see cref="SpellBodyShape"/> is drawn, GL-free: a class with a parameterless constructor anywhere in the
/// game assembly, found by <see cref="SpellShapes"/> through its <see cref="Shape"/> as a form is through its id. It
/// turns a body's view into the quads of this frame (<see cref="SpellSprite"/>: camera-facing, turned about an axis
/// or laid flat) and is stateless: what it knows of a body is its view and how long this side has seen it.
/// </summary>
internal interface ISpellShape
{
    /// <summary>The shape this class draws.</summary>
    SpellBodyShape Shape { get; }

    /// <summary>Adds this frame's quads of <paramref name="body"/>.</summary>
    void Draw(in ShapeBody body, List<SpellSprite> into);
}
