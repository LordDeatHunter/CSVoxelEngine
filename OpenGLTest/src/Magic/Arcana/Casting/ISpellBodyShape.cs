using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// How one <see cref="SpellBodyShape"/> is drawn, GL-free: the sprites (<see cref="SpellSprite"/>) a body of that shape
/// adds to the frame, read only from its <see cref="SpellBodyView"/>, so a client that mirrors the body draws exactly
/// what the side that simulates it draws. A class with a parameterless constructor anywhere in the game assembly,
/// found by <see cref="SpellBodyShapes"/> through its <see cref="Shape"/>, like the forms.
/// </summary>
internal interface ISpellBodyShape
{
    /// <summary>The shape this class draws.</summary>
    SpellBodyShape Shape { get; }

    /// <summary>Whether a body of this shape stays where it is between two snapshots: its velocity says something
    /// else (a pane's facing), so a mirror never moves it by it.</summary>
    bool Anchored => false;

    /// <summary>Whether a body of this shape sheds a spark trail as it flies (<see cref="SpellFeedback"/>); a shape that is
    /// a field rather than a thing in flight does not.</summary>
    bool Trails => false;

    /// <summary>Adds the sprites of <paramref name="body"/> at <paramref name="now"/> (seconds on the world's clock).</summary>
    void Draw(in SpellBodyView body, float now, List<SpellSprite> into);
}
