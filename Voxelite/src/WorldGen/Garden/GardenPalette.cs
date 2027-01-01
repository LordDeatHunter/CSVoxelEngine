using System;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// The blocks a garden is built of, resolved once after content is loaded. A garden's parts are recognized by their id
/// here, never by a per-id branch elsewhere; what a part does in play is its block's data (<c>siteLocked</c>, light,
/// bounce).
/// </summary>
internal static class GardenPalette
{
    static GardenPalette()
    {
        Turf = Id("garden_turf");
        Earth = Id("garden_earth");
        StonyEarth = Id("garden_stony_earth");
        Cobble = Id("garden_cobble");
        Leaves = Id("garden_leaves");
        LooseEarth = Id("garden_loose_earth");
        Root = Id("garden_root");
        UprightRoot = StructureCell.Pack(Root, Placement.UprightHollow);
        KeyPedestal = Id("garden_key_pedestal");
        Chest = Id("garden_chest");
        TreasuryChest = Id("garden_treasury_chest");
        GateLeaves = Id("garden_gate_leaves");
        GateLock = Id("garden_gate_lock");
        GateBud = Id("garden_gate_bud");
        GateThorn = Id("garden_gate_thorn");
        GateSymbol = Id("garden_gate_symbol");
        EmblemBloom = Id("garden_emblem_bloom");
        EmblemAntler = Id("garden_emblem_antler");
        Bellflower = Id("amber_bellflower");
        GlowfruitVine = Id("glowfruit_vine");
        HoneyMushroom = Id("honey_mushroom");
        GlowMushroom = Id("glow_mushroom");
        WallTorch = Id("wall_torch");
        WallVine = Id("cliff_vine");
        HangingVine = Id("jungle_vine");
        HangingMoss = Id("hanging_moss");
        TallGrass = Id("sky_tall_grass");
        Fern = Id("fern");
        Bush = Id("bush");
        Flowers = [Id("buttercup"), Id("poppy"), Id("cornflower"), Id("rose")];
        Rock = Id("mossy_cobblestone");
        OvergrownRock = Id("overgrown_stone");
        PlainRock = Id("skystone");
        PathGravel = Id("gravel");
        Statues = [Id("garden_statue"), Id("garden_statue_moon"), Id("garden_statue_sun"), Id("garden_statue_star")];
        StatueUpper = Id("garden_statue_upper");
        StatueRubble = Id("broken_statue");
        Waystone = Id("waystone_sky");
        WaystoneUpper = Id("waystone_sky_upper");
    }

    /// <summary>The full grass every floor is made of.</summary>
    internal static ushort Turf { get; }
    internal static ushort Earth { get; }
    internal static ushort StonyEarth { get; }
    internal static ushort Cobble { get; }
    internal static ushort Leaves { get; }
    /// <summary>The unlocked earth that closes a nook.</summary>
    internal static ushort LooseEarth { get; }
    internal static ushort Chest { get; }
    internal static ushort TreasuryChest { get; }
    internal static ushort Root { get; }
    internal static ushort KeyPedestal { get; }
    /// <summary>The packed cell of a great root standing upright.</summary>
    internal static int UprightRoot { get; }
    internal static ushort GateLeaves { get; }
    private static ushort GateLock { get; }
    private static ushort GateBud { get; }
    private static ushort GateThorn { get; }
    private static ushort GateSymbol { get; }
    internal static ushort EmblemBloom { get; }
    internal static ushort EmblemAntler { get; }
    internal static ushort Bellflower { get; }
    internal static ushort GlowfruitVine { get; }
    internal static ushort HoneyMushroom { get; }
    internal static ushort GlowMushroom { get; }
    internal static ushort WallTorch { get; }
    internal static ushort WallVine { get; }
    internal static ushort HangingVine { get; }
    internal static ushort HangingMoss { get; }
    internal static ushort TallGrass { get; }
    internal static ushort Fern { get; }
    internal static ushort Bush { get; }
    internal static ushort[] Flowers { get; }
    internal static ushort Rock { get; }
    internal static ushort OvergrownRock { get; }
    internal static ushort PlainRock { get; }
    internal static ushort PathGravel { get; }
    // By StatueSign
    private static ushort[] Statues { get; }
    /// <summary>The solid upper cell of every statue, and what a crumbled one leaves on its lower.</summary>
    internal static ushort StatueUpper { get; }
    internal static ushort StatueRubble { get; }
    internal static ushort Waystone { get; }
    internal static ushort WaystoneUpper { get; }

    /// <summary>The block a closed gate holds in its local cell: its kind's heart in the middle, which tells what opens it,
    /// leaves round it.</summary>
    internal static ushort GateBlock(GardenLink link, int u, int y, int v) =>
        y == link.FloorY + 2 && link.TryLocate(u, v, out _, out var across) && across == 0 ? HeartOf(link.Kind) : GateLeaves;

    /// <summary>The lower cell of a statue under <paramref name="sign"/>.</summary>
    internal static ushort StatueOf(StatueSign sign) => Statues[(int)sign];

    /// <summary>Whether a block is the lower cell of a statue still standing.</summary>
    internal static bool IsStatue(ushort block) => Array.IndexOf(Statues, block) >= 0;

    /// <summary>The block thorn vines over a doorway hold in their row (from 1) and column (-1 to 1): a knot of thorns in
    /// the middle, leaves round it.</summary>
    internal static ushort VineBlock(int row, int across) => row == 2 && across == 0 ? GateThorn : GateLeaves;

    /// <summary>What the middle of a gate may hold, one block a kind of gate.</summary>
    internal static ushort[] GateHearts => [GateLock, GateBud, GateThorn, GateSymbol];

    private static ushort HeartOf(GardenGateKind kind) => kind switch
    {
        GardenGateKind.Key => GateLock,
        GardenGateKind.Puzzle => GateBud,
        GardenGateKind.Fight => GateThorn,
        _ => GateSymbol,
    };

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
}
