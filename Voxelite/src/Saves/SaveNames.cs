using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Items;

namespace VoxelEngine.Saves;

/// <summary>
/// Namespaced content names for save files. Ids are handed out at startup in file-name
/// order (blocks, then items, sharing one id space), so adding, renaming or removing a single
/// JSON file renumbers everything after it; a save that stored raw ids would silently turn into
/// different blocks and items on the next run. Player and entity saves therefore reference
/// content by name and resolve it back to this run's id on load.
///
/// <para>
/// Every name is written with a <see cref="BlockPrefix"/> or <see cref="ItemPrefix"/>, and
/// <see cref="TryResolve"/> refuses a bare one: blocks and items may share a file name, and the prefix is what keeps such a
/// pair unambiguous. Molten materials live in their own 1-based id space and are named by
/// their file name without a prefix.
/// </para>
///
/// <para>
/// Both directions are GL-free, read-only registry lookups, valid once
/// <see cref="ContentRegistry.Load"/> has run, so any thread may call them.
/// </para>
/// </summary>
public static class SaveNames
{
    /// <summary>Prefix of a block name: <c>block/&lt;BlockType.Name&gt;</c>.</summary>
    public const string BlockPrefix = "block/";

    /// <summary>Prefix of a pure item name: <c>item/&lt;Item.SourceName&gt;</c>.</summary>
    public const string ItemPrefix = "item/";

    // Blocks that were renamed, by the name older saves still hold
    private static readonly Dictionary<string, string> RenamedBlocks = new(StringComparer.Ordinal)
    {
        ["flower"] = "rose",
        ["crystal_block"] = "sapphire_crystal",
        ["amethyst_ore"] = "amethyst_crystal",
        ["jade_ore"] = "jade_crystal",
        ["tanning_vat"] = "barrel",
        // Barrels became a station the player makes; the natural ones are crates now (saved facing 0 is north)
        ["provision_barrel"] = "provision_crate",
    };

    // Items that were renamed, by the name older saves still hold: a stack saved under one resolves to the item's
    // name of today instead of being dropped
    private static readonly Dictionary<string, string> RenamedItems = new(StringComparer.Ordinal)
    {
        ["crow_feather"] = "feather",
        // The book was called the Arcanum while the old codex still existed
        ["arcanum"] = "codex_arcana",
        ["bucket"] = "iron_bucket",
        // The dagger was forged whole for a day; its blade is a part now
        ["hot_steel_dagger"] = "hot_steel_dagger_head",
        // The bloomery's fitting was a found nozzle before it came from the T-rex
        ["masters_tuyere"] = "trex_windpipe",
    };

    // Blocks that are gone for an item, by the name older saves still hold: a stack of one is a stack of the item, while a
    // placed one loads as air
    private static readonly Dictionary<string, string> BlocksNowItems = new(StringComparer.Ordinal)
    {
        ["tnt"] = "dynamite",
    };

    // Quests that were renamed, by the id older saves still hold: crafting either book counts as crafting today's
    private static readonly Dictionary<string, string> RenamedQuests = new(StringComparer.Ordinal)
    {
        ["arcanum"] = "codex_arcana",
        ["arcana_codex"] = "codex_arcana",
        ["masters_tuyere"] = "trex_windpipe",
        ["tnt"] = "dynamite",
        ["tanning_vat"] = "barrel",
    };

    /// <summary>The id of today for a quest an older save holds under a former one, or null for an id never renamed.</summary>
    public static string? RenamedQuest(string id) => RenamedQuests.GetValueOrDefault(id);

    /// <summary>
    /// The save name of a block or item id, or null for air and for an id nothing is registered
    /// under. A synthetic item with no JSON behind it has no stable name either and also yields
    /// null; callers drop such an entry with a warning.
    /// </summary>
    public static string? NameOf(ushort id)
    {
        if (id == 0) return null;
        if (BlockType.ById[id] is { } block) return BlockPrefix + block.Name;
        if (ItemRegistry.TryGet(id) is { } item && item.SourceName.Length > 0)
            return ItemPrefix + item.SourceName;
        return null;
    }

    /// <summary>
    /// This run's id for a save name written by <see cref="NameOf"/>. False for null, empty,
    /// unprefixed and unknown names — save files are always written prefixed, and refusing a
    /// bare name is what keeps a block and an item sharing a file name apart.
    /// </summary>
    public static bool TryResolve(string? name, out ushort id)
    {
        id = 0;
        if (string.IsNullOrEmpty(name)) return false;
        if (name.StartsWith(BlockPrefix, StringComparison.Ordinal))
        {
            var block = name[BlockPrefix.Length..];
            return TryResolveBlock(block, out id)
                   || (BlocksNowItems.TryGetValue(block, out var now) && ContentRegistry.TryResolveItem(now, out id));
        }
        if (!name.StartsWith(ItemPrefix, StringComparison.Ordinal)) return false;
        var item = name[ItemPrefix.Length..];
        // The formerly sprite-only raw vessel is now its own placeable block.
        if (item == "crucible_raw") return ContentRegistry.TryResolveBlock(item, out id);
        return ContentRegistry.TryResolveItem(item, out id)
               || (RenamedItems.TryGetValue(item, out var renamed) && ContentRegistry.TryResolveItem(renamed, out id));
    }

    /// <summary>
    /// This run's id for a block's bare name as a chunk's saved palette holds it, today's name or a former one; false for
    /// an unknown name.
    /// </summary>
    public static bool TryResolveBlock(string name, out ushort id) =>
        ContentRegistry.TryResolveBlock(name, out id)
        || (RenamedBlocks.TryGetValue(name, out var renamed) && ContentRegistry.TryResolveBlock(renamed, out id));

    /// <summary>A saved name as it reads today: a renamed block's or item's present name, anything else unchanged.</summary>
    public static string Current(string name) => TryResolve(name, out var id) ? NameOf(id) ?? name : name;

    /// <summary>The file name of a molten material, or null for 0 ("no material") and
    /// anything out of range.</summary>
    public static string? MaterialNameOf(byte materialId) =>
        ContentRegistry.MoltenMaterialById(materialId)?.Name;

    /// <summary>This run's 1-based id of the molten material with that file name; false for
    /// null, empty and unknown names.</summary>
    public static bool TryResolveMaterial(string? name, out byte id)
    {
        id = 0;
        if (string.IsNullOrEmpty(name)) return false;
        if (ContentRegistry.MoltenMaterialByName(name) is not { } material) return false;
        id = material.Id;
        return true;
    }
}
