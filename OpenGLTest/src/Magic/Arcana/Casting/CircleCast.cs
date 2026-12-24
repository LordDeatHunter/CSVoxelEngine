using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// One accepted cast of a spell circle (its cost already billed), as <see cref="CircleCaster"/> runs it and the
/// feedback hook shows it: who cast it, with which staff and slot, what the circle compiled to and where it was aimed
/// from. The eye and the direction are copied out of the caster's context, which a server moves for every intent.
/// </summary>
/// <param name="Caster">The player the cast ran for.</param>
/// <param name="Staff">The staff in the caster's hand.</param>
/// <param name="Slot">The staff slot that was cast.</param>
/// <param name="Reading">What the slot's circle compiled to.</param>
/// <param name="Eye">The eye the cast was aimed from.</param>
/// <param name="Direction">The unit look it was aimed along.</param>
/// <param name="Continuing">Whether this is a further tick of a held form rather than a new cast: it plays no cast
/// sound or gesture.</param>
public readonly record struct CircleCast(PlayerContext Caster, StaffItem Staff, int Slot, SpellReading Reading,
    Vector3 Eye, Vector3 Direction, bool Continuing)
{
    /// <summary>The tip of the caster's staff as the cast left it; null for a cast judged without a world.</summary>
    public Vector3? Tip { get; init; }

    /// <summary>How much of a full charge it was released at, 0..1; the reading already carries it.</summary>
    public float Charge { get; init; }

    /// <summary>Whether it was cast on the caster itself (sneak + right-click: <see cref="Self.SelfCast"/>).</summary>
    public bool OnSelf { get; init; }
}
