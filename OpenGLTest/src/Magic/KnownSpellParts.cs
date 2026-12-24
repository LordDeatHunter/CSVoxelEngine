using VoxelEngine.Content.Spells;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic;

/// <summary>
/// The one known-part rule the spell builder UI, the client's bind prediction and the server's
/// <see cref="Networking.ServerSide.InventoryIntentRules"/> share: creative knows every part, a reagent is
/// never learned (holding its item is what it takes, <see cref="ReagentCost"/>), otherwise the inventory's
/// saved set decides (<see cref="Inventory.KnowsPart"/>), which nothing in the game adds to anymore.
/// </summary>
internal static class KnownSpellParts
{
    /// <summary>Whether a player with <paramref name="inventory"/> may use <paramref name="part"/>.</summary>
    public static bool Knows(Inventory inventory, SpellPart part, bool creative) =>
        creative || part.Kind == SpellPartKind.Reagent || inventory.KnowsPart(part.Key);
}
