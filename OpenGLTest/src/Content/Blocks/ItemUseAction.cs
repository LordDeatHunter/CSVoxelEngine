using VoxelEngine.Items;
using VoxelEngine.Simulation;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What right-clicking while holding a pure item does, from the <c>use.action</c> field of
/// <c>assets/data/items/&lt;group&gt;/&lt;name&gt;.json</c>. A fluid action swaps the item for its
/// <c>use.result</c> when it succeeds, so a bucket and a full bucket alternate on the
/// same button; a stack action spends one unit from its stack instead, so it stays a
/// plain pickup. An item without an action is only ever a pickup.
/// </summary>
public enum ItemUseAction
{
    /// <summary>No use behavior.</summary>
    None,

    /// <summary>Scoops the targeted fluid source into the item (bucket).</summary>
    PickupFluid,

    /// <summary>Pours a fluid source into the targeted cell (water bucket).</summary>
    PlaceFluid,

    /// <summary>
    /// Builds up a multi-state block (flint on a pebble pile): augments the targeted pile
    /// or grounds a fresh one, spending one unit. See <see cref="Item.UseBlockId"/>.
    /// </summary>
    PlaceStack,

    /// <summary>
    /// Lays one ingot onto an ingot pile (mixed metals, up to the pile's capacity) or grounds a fresh pile. See
    /// <see cref="Item.UseBlockId"/> (the pile block) and <see cref="Item.IngotBlockId"/> (the model drawn for it).
    /// </summary>
    PlaceIngot,

    /// <summary>
    /// Strikes a spark at a fully built firepit (a max-count branch pile): a chance per
    /// use to light it, spending durability (or, for an item with none, one unit) instead of morphing. See
    /// <see cref="Item.UseBlockId"/> and <see cref="Item.UseChance"/>.
    /// </summary>
    IgniteCampfire,

    /// <summary>
    /// Restores health to the player the use runs for (a bandage), spending one unit. Refused
    /// at full health, so the stack is never spent for nothing. On a server the Use intent heals
    /// the sending player's own pool.
    /// </summary>
    Heal,

    /// <summary>
    /// Grows what the targeted cell is by one use of fertilizer (ash): the tree it belongs to by a few pulses (a trunk or a
    /// canopy), or the growing crop it holds by a few stages toward ripe. Spends one unit. Refused on anything else, and on
    /// a crop that is already ripe.
    /// </summary>
    Grow,

    /// <summary>
    /// Plants a sapling of the item's <see cref="Item.UseTreeName"/> species on the aimed ground
    /// (an acorn on dirt or grass), spending one unit. The sapling then grows on its own
    /// (<see cref="SaplingManager"/>). Refused where the species cannot root.
    /// </summary>
    PlantTree,

    /// <summary>
    /// The Codex Arcana, the open book of the new magic: held, its right-click scans what the holder looks at or opens the
    /// book's menu (<see cref="VoxelEngine.Magic.Book.HeldBook"/>). The local player's input owns the button; the click
    /// itself changes nothing, so a server's Use replay claims nothing.
    /// </summary>
    Codex,

    /// <summary>
    /// The Field Guide, the early book the Codex Arcana is made from: held open like it, its right-click opens the same
    /// pages without the arcane ones (<see cref="VoxelEngine.Magic.Book.HeldBook.IsAny(Items.Item)"/>). The click itself
    /// changes nothing.
    /// </summary>
    FieldGuide,

    /// <summary>
    /// Restores the item's <c>restoresMana</c> share of the mana pool to the player the use runs for (a
    /// mana draught, <see cref="RestoreManaItem"/>), spending one unit. Refused, and not spent, at a full pool.
    /// </summary>
    RestoreMana,

    /// <summary>
    /// Gives the player the use runs for the status effect of the item's <c>drink</c> object (a tea,
    /// <see cref="DrinkItem"/>), spending one unit. Refused, and not spent, while that effect is still on them.
    /// </summary>
    Drink,

    /// <summary>
    /// Wakes the boss named by the item's <c>use.entity</c> at the aimed cell (a dragonfly wing, a suspicious acorn,
    /// <see cref="SummonItem"/>), spending one unit. Refused, and not spent, where the boss cannot be summoned (the worm
    /// outside the desert or with one alive, the ent off soil or without room for a tree).
    /// </summary>
    Summon,

    /// <summary>
    /// Sets up the fixture named by the item's <c>use.entity</c> (a training dummy, <see cref="PlaceEntityItem"/>) at the
    /// aimed face, facing the player, spending one unit. Refused, and not spent, where its body does not fit.
    /// </summary>
    PlaceEntity,

    /// <summary>
    /// Marks on the player's map the nearest place of the item's <c>use.place</c> kind they have not marked yet (a tower
    /// map's battle tower, never a conquered one, or a volcano map's volcano; <see cref="PlaceMapItem"/>), searched in
    /// the background and spending one unit once it is found. Refused, and not spent, when none lies within the locate
    /// range.
    /// </summary>
    MarkPlace,

    /// <summary>
    /// Discovers the waystone the item is bound to (a waystone scroll, <see cref="Items.WaystoneScrollItem"/>), leaving its
    /// <c>use.result</c>. Refused, and kept, when it is empty or its waystone is known already or lost.
    /// </summary>
    DiscoverWaystone,

    /// <summary>
    /// Opens the side configuration of the pipe, stamp mill or sawmill under the crosshair (a wrench, plans/TODO.md P-20,
    /// <c>Interaction.SideConfigInteraction</c>): each side's connection and role. The click itself changes nothing and
    /// spends nothing; the panel's changes go to the server as their own intents.
    /// </summary>
    ConfigureSides,

    /// <summary>
    /// Opens the chest search of a magnifying glass (<see cref="Simulation.Chests.ChestFilter"/>): while the glass is held,
    /// the nearby chests holding nothing of that name are drawn dark. The click itself changes nothing and spends nothing.
    /// </summary>
    FilterChests,

    /// <summary>
    /// Tills the aimed block into its <c>tillsTo</c> block (a hoe turning dirt or grass into farmland,
    /// <see cref="Farming.TillItem"/>), wearing the tool and waiting out its use delay. Refused on a block that does not
    /// till or whose top is covered.
    /// </summary>
    Till,

    /// <summary>
    /// Plants the item's <see cref="Item.UseBlockId"/> crop on the aimed soil (seeds on farmland,
    /// <see cref="Farming.PlantCropItem"/>), spending one unit. Refused anywhere the crop cannot stand.
    /// </summary>
    PlantCrop,

    /// <summary>
    /// Drains latex from the tap hole under the crosshair into the fluid container in the offhand while right-click is
    /// held (a sap extractor, <c>Simulation.Tapping.TapInteraction</c>). The click is claimed by the tap interaction,
    /// never by the item's own use.
    /// </summary>
    TapSap,

    /// <summary>
    /// Turns the chest under the crosshair into the item's <see cref="Item.UseBlockId"/> chest, contents and all, when it is
    /// one of its <see cref="Item.UpgradesFrom"/> (a chest upgrade kit, <c>Interaction.Upgrades.ChestUpgradeInteraction</c>),
    /// spending one unit. The click is claimed by that interaction, never by the item's own use.
    /// </summary>
    UpgradeChest,
}
