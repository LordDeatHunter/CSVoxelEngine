using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Magic.Book;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The aspects line of the look-at label, GL-free: with the Codex Arcana in hand, a studied thing shows what it carries
/// (<see cref="Amounts"/>) and one not studied yet says so (<see cref="Studied"/> false). Without the book, or for a
/// thing that carries nothing, there is no line (<see cref="For"/> returns null). A studied creature that can be tamed also
/// shows its <see cref="Foods"/>.
/// </summary>
public readonly record struct LookAspects(IReadOnlyList<AspectAmount> Amounts, bool Studied,
    IReadOnlyList<ushort>? Foods = null)
{
    /// <summary>The line for the thing with study key <paramref name="thing"/> (<see cref="ArcanaThings"/>);
    /// <paramref name="tame"/> is a creature's.</summary>
    public static LookAspects? For(Inventory inventory, string? thing, TameSpec? tame = null)
    {
        if (thing == null || !HeldBook.IsHeld(inventory)) return null;
        var carried = ArcanaSources.ForThing(thing);
        if (carried.Count == 0) return null;
        var studied = inventory.Arcana.Scanned.Contains(thing);
        return new LookAspects(carried, studied, studied ? tame?.Foods() : null);
    }
}
