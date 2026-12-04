namespace VoxelEngine.Content.Definitions;

/// <summary>
/// A block's JSON <c>harvest</c>: a right-click (or a scythe's sweep) on a cell in its <see cref="Ripe"/> stage rolls
/// <see cref="Loot"/> and sets the cell back to its <see cref="Reset"/> stage, leaving the block standing (a ripe crop,
/// a cotton plant in boll). Both stages index the block's <c>stages</c>. Parsed into a
/// <see cref="Blocks.HarvestProfile"/>.
/// </summary>
public sealed class HarvestDefinition
{
    /// <summary>The loot table a harvest rolls (also rolled, on top of the block's own loot, when a ripe cell breaks).</summary>
    public string? Loot { get; set; }

    /// <summary>The stage a cell can be harvested in.</summary>
    public int? Ripe { get; set; }

    /// <summary>The stage a harvest leaves the cell in.</summary>
    public int? Reset { get; set; }
}
