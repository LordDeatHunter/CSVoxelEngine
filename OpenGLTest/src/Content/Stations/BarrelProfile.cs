using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// How one kind of barrel behaves, compiled from its block's <c>barrel</c> object (<see cref="BlockType.Barrel"/>): how much
/// it holds, what it keeps dry and where its inside is. What it does to what is in it are the barrel recipes
/// (<see cref="Recipes.BarrelRecipe"/>), and the rules every barrel shares live in
/// <see cref="Simulation.Barrels.BarrelRules"/>.
/// </summary>
/// <param name="CapacityMl">Milliliters of liquid it holds over every liquid in it (<c>capacityMl</c>).</param>
/// <param name="Stores">What it keeps while it is dry (<c>stores</c>).</param>
/// <param name="Width">How wide its eight-sided inside is, side to side, in blocks (<c>inside.width</c>).</param>
/// <param name="FloorY">Height of its floor in the cell, 0..1 (<c>inside.floor</c>).</param>
/// <param name="BrimY">Height a full barrel's surface stands at, 0..1 (<c>inside.brim</c>).</param>
public sealed record BarrelProfile(int CapacityMl, IReadOnlyList<BarrelStore> Stores, float Width, float FloorY, float BrimY)
{
    /// <summary>The block whose item is this barrel with something in it (the one with <c>filledFormOf</c> naming it):
    /// one instance each, while empty barrels stack. Set once every block is loaded.</summary>
    public ushort FilledId { get; internal set; }

    /// <summary>The store that explodes, or null for a barrel that never does.</summary>
    public BarrelStore? Powder { get; } = Stores.FirstOrDefault(store => store.Charge != null);

    /// <summary>The store that is the fuse of <see cref="Powder"/>, or null.</summary>
    public BarrelStore? Fuse { get; } = Stores.FirstOrDefault(store => store.FuseSeconds > 0f);

    /// <summary>What it keeps of <paramref name="itemId"/> while dry, or null when it stores none.</summary>
    public BarrelStore? StoreOf(ushort itemId)
    {
        foreach (var store in Stores)
            if (store.ItemId == itemId) return store;
        return null;
    }
}
