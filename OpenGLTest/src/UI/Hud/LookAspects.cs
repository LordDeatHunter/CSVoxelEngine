using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The aspects line of the look-at label, GL-free: with the Codex Arcana in hand, a studied thing shows what it carries
/// (<see cref="Amounts"/>) and one not studied yet says so (<see cref="Studied"/> false). Without the book, or for a
/// thing that carries nothing, there is no line (<see cref="For"/> returns null).
/// </summary>
public readonly record struct LookAspects(IReadOnlyList<AspectAmount> Amounts, bool Studied)
{
    /// <summary>The line for the thing with study key <paramref name="thing"/> (<see cref="ArcanaThings"/>).</summary>
    public static LookAspects? For(Inventory inventory, string? thing)
    {
        if (thing == null || !HeldBook.IsHeld(inventory)) return null;
        var carried = ArcanaSources.ForThing(thing);
        if (carried.Count == 0) return null;
        return new LookAspects(carried, inventory.Arcana.Scanned.Contains(thing));
    }
}
