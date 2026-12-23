using System.Numerics;
using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Magic;

/// <summary>
/// One accepted cast, as the effect hook receives it: who cast it, with which staff and slot, the
/// resolved design and its compiled stats (the mana already billed), and where it was aimed from.
/// <paramref name="Eye"/> and <paramref name="Direction"/> are copied out of the caster's context,
/// because a server reuses one <see cref="PlayerContext"/> per player and moves it for every intent.
/// </summary>
/// <param name="Caster">The player the cast ran for.</param>
/// <param name="Staff">The staff in the caster's hand.</param>
/// <param name="Slot">The staff slot that was cast.</param>
/// <param name="Design">The slot's spell, every stage of it.</param>
/// <param name="Stats">What the design compiled to against the staff's tags and stage limit.</param>
/// <param name="Eye">The eye the cast left from.</param>
/// <param name="Direction">The unit aim the cast left along.</param>
/// <param name="Continuing">Whether this is a further delivery of a held channel rather than a new cast: it rolls no
/// fizzle and plays no cast sound or gesture.</param>
public readonly record struct SpellCast(PlayerContext Caster, StaffItem Staff, int Slot,
    SpellDesign Design, SpellStats Stats, Vector3 Eye, Vector3 Direction, bool Continuing = false)
{
    /// <summary>The tip of the caster's staff as the cast left it (<see cref="Tip.StaffTips"/>); null for a cast judged
    /// without a world, which leaves from the eye.</summary>
    public Vector3? Tip { get; init; }
}
