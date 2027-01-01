using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// The blocks a pyramid is built of, resolved once after content is loaded. Every pyramid part is recognized by its id here
/// (a worldgen-only part means nothing outside its site), never by a per-id branch elsewhere; what a part does in play is
/// its block's data (<c>siteLocked</c>, contact, falling).
/// </summary>
internal static class PyramidPalette
{
    static PyramidPalette()
    {
        Bricks = Id("pyramid_bricks");
        Carved = Id("pyramid_bricks_carved");
        Tiles = Id("pyramid_tiles");
        TileSlab = Id("pyramid_tiles_slab");
        Pillar = Id("pyramid_pillar");
        Sarcophagus = Id("sarcophagus");
        SarcophagusFoot = Id("sarcophagus_foot");
        DartTrap = Id("dart_trap");
        SpikeTrap = Id("spike_trap");
        SpikeTrapArmed = Id("spike_trap_armed");
        Spikes = Id("spike_trap_spikes");
        PressureTile = Id("pyramid_pressure_tile");
        CrackedTiles = Id("pyramid_cracked_tiles");
        HiddenWall = Id("pyramid_false_wall");
        PlugBricks = Id("pyramid_bricks_cracked");
        SandHatch = Id("pyramid_sand_hatch");
        Seal = Id("pyramid_seal");
        SlabMiddles = SlabColumn("middle");
        SlabNear = SlabColumn("near");
        SlabFar = SlabColumn("far");
        Chest = Id("pyramid_chest");
        Brazier = Id("brazier");
        Sand = Id("sand");
        Rubble = Id("cobbled_sandstone");
        Urn = Id("clay_urn");
        Pot = Id("clay_pot");
        Skull = Id("bleached_skull");
        Gold = Id("gold_block");
        HoardMetals = [Gold, Id("electrum_block"), Id("silver_block"), Id("bronze_block"), Id("copper_block")];
        Cobweb = Id("cobweb");
        Waystone = Id("waystone_pyramid");
        WaystoneUpper = Id("waystone_pyramid_upper");
        MuralQuarters =
        [
            Id("pyramid_mural_bottom_left"), Id("pyramid_mural_bottom_right"),
            Id("pyramid_mural_top_left"), Id("pyramid_mural_top_right"),
        ];
    }

    internal static ushort Bricks { get; }
    internal static ushort Carved { get; }
    internal static ushort Tiles { get; }
    internal static ushort TileSlab { get; }
    internal static ushort Pillar { get; }
    /// <summary>A sarcophagus's head half and, in the cell behind it, its foot half (one block two cells long).</summary>
    internal static ushort Sarcophagus { get; }
    internal static ushort SarcophagusFoot { get; }
    internal static ushort DartTrap { get; }
    internal static ushort SpikeTrap { get; }
    internal static ushort SpikeTrapArmed { get; }
    internal static ushort Spikes { get; }
    internal static ushort PressureTile { get; }
    internal static ushort CrackedTiles { get; }
    internal static ushort HiddenWall { get; }
    /// <summary>The mineable look-alike brick plugging a sealed-off side room's mouth (not site-locked).</summary>
    internal static ushort PlugBricks { get; }
    internal static ushort SandHatch { get; }
    internal static ushort Seal { get; }
    internal static ushort Chest { get; }
    // The slab that seals the burial chamber for a fight, each column by row from the floor: its middle, its edge toward
    // -X or -Z and its edge toward +X or +Z
    private static ushort[] SlabMiddles { get; }
    private static ushort[] SlabNear { get; }
    private static ushort[] SlabFar { get; }
    internal static ushort Brazier { get; }
    internal static ushort Sand { get; }
    internal static ushort Rubble { get; }
    internal static ushort Urn { get; }
    internal static ushort Pot { get; }
    internal static ushort Skull { get; }
    internal static ushort Gold { get; }
    // The metals a hoard is heaped of, gold among them
    private static ushort[] HoardMetals { get; }
    internal static ushort Cobweb { get; }
    /// <summary>The pyramid's one waystone's lower half and, over it, its upper half (<see cref="PyramidWaystone"/>).</summary>
    internal static ushort Waystone { get; }
    internal static ushort WaystoneUpper { get; }
    // The mural's quarters: the lower left and right, then the upper
    private static ushort[] MuralQuarters { get; }

    /// <summary>The chest tiers (<c>blocks/storage/pyramid_chest.json</c>'s <c>chest.tiers</c>): a tomb's, a reward room's (the
    /// hidden niche and the false burial chamber) and the treasury's one.</summary>
    internal const int TombTier = 0;
    internal const int RewardTier = 1;
    internal const int TreasuryTier = 2;

    /// <summary>The block of the fight's slab at <paramref name="row"/> from the floor (0..2), <paramref name="toward"/> steps
    /// from its middle along the world axis it lies on (-1..1).</summary>
    internal static ushort SlabBlock(int row, int toward) =>
        (toward == 0 ? SlabMiddles : toward < 0 ? SlabNear : SlabFar)[row];

    /// <summary>The metal block a hoard's <paramref name="roll"/> gives.</summary>
    internal static ushort HoardMetal(ulong roll) => HoardMetals[roll % (ulong)HoardMetals.Length];

    /// <summary>The block of a quarter of the mural (<see cref="PyramidMural"/>), as somebody facing it sees it.</summary>
    internal static ushort MuralQuarter(bool top, bool right) => MuralQuarters[(top ? 2 : 0) + (right ? 1 : 0)];

    /// <summary>The engine facing (north -Z 0, south +Z 1, west -X 2, east +X 3) of a front looking along world (dx, dz).</summary>
    internal static byte FacingOf(int dx, int dz) => dz < 0 ? (byte)0 : dz > 0 ? (byte)1 : dx < 0 ? (byte)2 : (byte)3;

    private static ushort[] SlabColumn(string column) =>
        [Id($"pyramid_slab_{column}_low"), Id($"pyramid_slab_{column}"), Id($"pyramid_slab_{column}_high")];

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
}
