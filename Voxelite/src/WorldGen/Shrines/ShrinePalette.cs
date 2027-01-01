using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>The blocks a jungle shrine is built of, resolved once after content is loaded.</summary>
internal static class ShrinePalette
{
    static ShrinePalette()
    {
        Stone = Id("shrine_stone");
        Mossy = Id("shrine_stone_mossy");
        Cracked = Id("shrine_stone_cracked");
        Carved = Id("shrine_stone_carved");
        CarvedMirrored = Id("shrine_stone_carved_mirrored");
        Fret = Id("shrine_stone_fret");
        Pillar = Id("shrine_pillar");
        Stairs = Id("shrine_stone_stairs");
        Slab = Id("shrine_stone_slab");
        Door = Id("shrine_door");
        DoorBolt = Id("shrine_door_bolt");
        DartMask = Id("shrine_dart_mask");
        ToadTile = Id("shrine_pressure_tile");
        SpikeTrap = Id("shrine_spike_trap");
        SpikeTrapArmed = Id("shrine_spike_trap_armed");
        Spikes = Id("shrine_spikes");
        Tablet = Id("shrine_tablet");
        Legend = Id("shrine_legend");
        Bowl = Id("shrine_bowl");
        Chest = Id("shrine_chest");
        Roots = Id("strangler_root");
        Vine = Id("cliff_vine");
        Waystone = Id("waystone_jungle");
        WaystoneUpper = Id("waystone_jungle_upper");
        Brazier = Id("brazier");
        GlowMoss = Id("glow_moss");
        HoardMetals = [Id("gold_block"), Id("silver_block"), Id("copper_block"), Id("bronze_block")];
        Jade = Id("jade_crystal");
        Urn = Id("clay_urn");
        Pot = Id("clay_pot");
        Skull = Id("bleached_skull");
        Cobweb = Id("cobweb");
    }

    internal static ushort Stone { get; }
    internal static ushort Mossy { get; }
    internal static ushort Cracked { get; }
    /// <summary>The carved stone and its twin with the serpents the other way round, set by <see cref="ShrineCarvings"/>.</summary>
    internal static ushort Carved { get; }
    /// <inheritdoc cref="Carved"/>
    internal static ushort CarvedMirrored { get; }
    internal static ushort Fret { get; }
    internal static ushort Pillar { get; }
    internal static ushort Stairs { get; }
    internal static ushort Slab { get; }
    internal static ushort Door { get; }
    /// <summary>The bolt in the lower door; its state is the notches it was heaved up.</summary>
    internal static ushort DoorBolt { get; }
    internal static ushort DartMask { get; }
    internal static ushort ToadTile { get; }
    internal static ushort SpikeTrap { get; }
    internal static ushort SpikeTrapArmed { get; }
    internal static ushort Spikes { get; }
    /// <summary>A number tablet; its state is the number less one.</summary>
    internal static ushort Tablet { get; }
    internal static ushort Legend { get; }
    /// <summary>An offering bowl; its state is the stones in it.</summary>
    internal static ushort Bowl { get; }
    internal static ushort Chest { get; }
    internal static ushort Roots { get; }
    internal static ushort Vine { get; }
    internal static ushort Waystone { get; }
    internal static ushort WaystoneUpper { get; }
    internal static ushort Brazier { get; }
    internal static ushort GlowMoss { get; }
    /// <summary>The metals the treasure's step is laid with, one to a shrine.</summary>
    internal static ushort[] HoardMetals { get; }
    internal static ushort Jade { get; }
    internal static ushort Urn { get; }
    internal static ushort Pot { get; }
    internal static ushort Skull { get; }
    internal static ushort Cobweb { get; }

    /// <summary>The chest tiers (<c>blocks/storage/shrine_chest.json</c>'s <c>chest.tiers</c>).</summary>
    internal const int RoomTier = 0;
    internal const int TreasureTier = 1;

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
}
