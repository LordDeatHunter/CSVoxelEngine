using VoxelEngine.Content;
using VoxelEngine.Items;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>What the waterfall room is built of, resolved once after content is loaded.</summary>
internal static class WaterfallBlocks
{
    /// <summary>The fluid that restores what is petrified, and the glowing pebbles under it.</summary>
    internal static ushort Water { get; } = ContentRegistry.RequireBlock("restoring_water").Id;
    internal static ushort PoolBed { get; } = ContentRegistry.RequireBlock("garden_pool_bed").Id;

    /// <summary>The cliff the water falls down and the pool's rim, broken up with the garden's own cobble.</summary>
    internal static ushort Rock { get; } = ContentRegistry.RequireBlock("garden_wet_rock").Id;

    /// <summary>Whether a piece of furniture is the cliff's or the rim's rock, which plants may hide.</summary>
    internal static bool IsRim(ushort block) => block == Rock || block == GardenPalette.Cobble;

    /// <summary>The pedestal the petrified key lies on: state <see cref="KeyThere"/> with it, <see cref="KeyGone"/>
    /// bare.</summary>
    internal static ushort Pedestal { get; } = ContentRegistry.RequireBlock("garden_petrified_key").Id;
    internal const byte KeyThere = 0;
    internal const byte KeyGone = 1;

    /// <summary>The petrified key as an item.</summary>
    internal static ushort KeyItem { get; } = ItemRegistry.RequireItem("petrified_key").Id;
}
