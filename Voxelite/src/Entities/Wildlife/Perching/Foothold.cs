using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife.Perching;

/// <summary>
/// The one point a <see cref="FlyingAnimal"/>'s feet rest on while it sits: on the drawn wood of a branch
/// (<see cref="BlockFoothold"/>) or on a hanging wire (<see cref="WireFoothold"/>). A body's collision box is far wider than a
/// limb, so a bird only held up by its box stands in the air beside it; on a foothold it is held exactly there instead.
/// </summary>
internal abstract record Foothold(Vector3 Point)
{
    /// <summary>Whether what it is on is still there; the bird flies off when not.</summary>
    public abstract bool Holds(ChunkManager chunks);

    /// <summary>The way a bird faces on it, or null for any.</summary>
    public virtual float? Yaw => null;
}
