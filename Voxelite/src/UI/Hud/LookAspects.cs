using System.Collections.Generic;
using Voxelite.Content.Arcana;
using Voxelite.Entities.Taming;
using Voxelite.Magic.Book;
using Voxelite.UI.InventoryPanel;

namespace Voxelite.UI.Hud;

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
