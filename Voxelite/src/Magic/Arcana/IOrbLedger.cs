using System.Collections.Generic;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// Where a bind takes filled orbs from and puts empty ones back: the player's inventory
/// (<see cref="InventoryOrbLedger"/>) or, in a test, a plain count table. <see cref="CircleBinding"/> asks
/// <see cref="Fits"/> before it <see cref="Apply"/>s, so a refused bind changes nothing.
/// </summary>
public interface IOrbLedger
{
    /// <summary>How many of <paramref name="orb"/> are held.</summary>
    int CountOf(OrbItem orb);

    /// <summary>Whether the whole signed change (negative = take, positive = give) could be applied: every take is
    /// held and every give fits.</summary>
    bool Fits(IReadOnlyDictionary<OrbItem, int> delta);

    /// <summary>Applies a change <see cref="Fits"/> accepted.</summary>
    void Apply(IReadOnlyDictionary<OrbItem, int> delta);
}
