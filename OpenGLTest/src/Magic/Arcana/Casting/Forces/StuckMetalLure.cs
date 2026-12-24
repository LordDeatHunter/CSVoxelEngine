using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forces;

/// <summary>
/// The one place the gravity forms ask whether a mob carries stuck metal shards, which draw gravity (and storm) spells
/// to it: a slam's ring moves onto such a mob near where it was aimed. The shards belong to the metal forms'
/// <c>StuckMetal</c> (the other form session's work); until it is merged in, no mob carries any.
/// </summary>
internal static class StuckMetalLure
{
    /// <summary>Whether gravity spells are drawn to <paramref name="mob"/>.</summary>
    // MERGE: return StuckMetal.Has(mob) once the metal forms are in
    public static bool Draws(Mob mob) => false;
}
