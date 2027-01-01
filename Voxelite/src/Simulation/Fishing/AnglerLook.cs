using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// What a player's held rod shows, for the renderer: where its line ends (<see cref="Lure"/>, the cast lure's position,
/// or null while nothing is cast and the hook dangles under the tip), whether a fish pulls it taut (<see cref="Taut"/>)
/// and the bait on its hook (<see cref="Bait"/>, 0 for none; drawn at the dangling hook, or under the lure once cast).
/// </summary>
public readonly record struct AnglerLook(Vector3? Lure, bool Taut, ushort Bait)
{
    /// <summary>What player <paramref name="playerId"/>'s rod shows: its lure among <paramref name="lures"/> (taut while a
    /// fish has it, with that lure's bait), or with none out the dangling hook baited with <paramref name="heldBait"/>.</summary>
    public static AnglerLook Of(int playerId, IReadOnlyList<FishingLure> lures, ushort heldBait)
    {
        foreach (var lure in lures)
            if (lure.OwnerId == playerId) return new AnglerLook(lure.Position, lure.IsBitten, lure.BaitId);
        return new AnglerLook(null, false, heldBait);
    }
}
