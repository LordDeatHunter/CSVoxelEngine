using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// One landing for a form made of several bodies (a volley's shards): each body says when it ends, and the last one
/// to end reports the form's landing (<see cref="FormWorld.Land"/>) where it ended, struck if any of them hit a mob,
/// so the traits that act where a spell lands (pull, glow, blind, devour) act once per cast, not once per body.
/// Authoritative only.
/// </summary>
internal sealed class SharedLanding(FormCast cast, int bodies)
{
    private int _left = bodies;
    private bool _struck;

    /// <summary>A body of the form ended at <paramref name="at"/>, having hit a mob or not.</summary>
    public void Ended(Vector3 at, bool struck, float size = 1f)
    {
        _struck |= struck;
        if (--_left != 0) return;
        cast.World.Land(cast, at, size, _struck);
    }
}
