using System.Collections.Generic;
using VoxelEngine.Content;

namespace VoxelEngine.UI;

/// <summary>
/// The item or block drawn beside each page title and section header, by content name: the UI's one table of them, so a
/// header names its icon here rather than in its renderer. A name resolves to an id through the content registry (a block
/// first, then an item), cached; one that does not resolve draws no icon.
/// </summary>
public static class HeaderIcons
{
    public const string Worlds = "grass";
    public const string Multiplayer = "item/compass";
    public const string Host = "anvil";
    public const string NewWorld = "grass";
    public const string EditWorld = "item/primitive_pickaxe";
    public const string Server = "item/compass";
    public const string Character = "item/leather_tunic";
    public const string Settings = "item/wrench";
    public const string Paused = "item/clock";
    public const string Inventory = "bronze_chest";
    public const string SpellWorkbench = "item/crystal_staff";

    /// <summary>The main page's entries' icons, in the order of <c>MainMenuLayout.Labels.Main</c>.</summary>
    public static readonly string[] Entries =
        ["item/bronze_pickaxe", "item/compass", "item/bronze_cap", "item/bronze_gear", "oak_door"];

    /// <summary>Each settings section's icon, by its name in <c>SettingsRows.Sections</c>.</summary>
    public static readonly IReadOnlyDictionary<string, string> Sections = new Dictionary<string, string>
    {
        ["Display"] = "glass",
        ["Quality"] = "sapphire_crystal",
        ["Graphics"] = "blue_lamp",
        ["Gameplay"] = "item/primitive_pickaxe",
        ["Water"] = "item/water_bucket",
        ["Audio"] = "bellows",
        ["Controls"] = "item/compass",
    };

    private static readonly Dictionary<string, ushort> Resolved = new();

    /// <summary>The id <paramref name="name"/> names (a bare name a block first, then an item; an <c>item/</c> prefix
    /// an item only), or 0 when none does.</summary>
    public static ushort IdOf(string name)
    {
        if (Resolved.TryGetValue(name, out var id)) return id;
        const string itemPrefix = "item/";
        if (name.StartsWith(itemPrefix))
            ContentRegistry.TryResolveItem(name[itemPrefix.Length..], out id);
        else if (!ContentRegistry.TryResolveBlock(name, out id))
            ContentRegistry.TryResolveItem(name, out id);
        Resolved[name] = id;
        return id;
    }
}
