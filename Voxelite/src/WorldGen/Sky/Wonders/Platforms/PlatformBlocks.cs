using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>What the hanging platforms are built of: the sky people's building set, and the goods they left.</summary>
internal static class PlatformBlocks
{
    internal static readonly ushort Rope = Id("rope"), Chain = Id("chain"), Vine = Id("sky_vine");

    internal static readonly ushort Planks = Id("windcedar_planks"), PlankSlab = Id("windcedar_planks_slab"), PlankStairs = Id("windcedar_planks_stairs"),
        Beam = Id("windcedar_beam"), Fence = Id("windcedar_fence"), CarvedWood = Id("carved_windcedar");

    internal static readonly ushort Bricks = Id("skystone_bricks"), BrickSlab = Id("skystone_bricks_slab"), BrickStairs = Id("skystone_bricks_stairs"),
        BrickWall = Id("skystone_bricks_wall"), Tiles = Id("skystone_tiles"), CarvedStone = Id("carved_skystone"), Rough = Id("cobbled_skystone"),
        Weathered = Id("weathered_skystone");

    internal static readonly ushort Roof = Id("slate_roof_tiles"), RoofSlab = Id("slate_roof_tiles_slab"), RoofStairs = Id("slate_roof_tiles_stairs"),
        Eave = Id("slate_roof_eave"), EaveCorner = Id("slate_roof_eave_corner");

    internal static readonly ushort Plaster = Id("framed_plaster"), PlasterPost = Id("framed_plaster_post"), PlasterCrossed = Id("framed_plaster_crossed"),
        Screen = Id("paper_screen");

    /// <summary>State 0 hangs under a block, <see cref="Standing"/> stands on one.</summary>
    internal static readonly ushort Lantern = Id("paper_lantern");
    internal const byte Standing = 1;

    internal static readonly ushort Brazier = Id("brazier"), Bell = Id("bronze_bell"), TeaTable = Id("tea_table"), LowTable = Id("low_table"),
        Mat = Id("straw_mat"), Quilt = Id("sky_quilt"), Pillow = Id("sky_quilt_pillow");

    internal static readonly ushort Provisions = Id("provision_crate"), Crate = Id("wooden_crate"), ToolCrate = Id("tool_crate"), Pot = Id("clay_pot"),
        Urn = Id("clay_urn");

    internal static readonly ushort HomeChest = Id("sky_home_chest"), TeaChest = Id("sky_tea_chest"), HeirloomChest = Id("sky_heirloom_chest");

    internal static readonly ushort Waystone = Id("waystone_sky"), WaystoneUpper = Id("waystone_sky_upper");

    internal static readonly ushort Turf = Id("sky_grass"), Bush = Id("bush"), Fern = Id("fern"), FrostFern = Id("frost_fern"), Cornflower = Id("cornflower");

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
}
