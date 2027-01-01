using VoxelEngine.Content.Loot;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What harvesting a cell of a block does (its JSON <c>harvest</c>, <see cref="BlockType.Harvest"/>): a cell whose state
/// byte is the <see cref="Ripe"/> stage yields <see cref="Loot"/> and goes back to the <see cref="Reset"/> stage, the
/// block itself staying put. A crop ripens upward (reset below ripe, its farmland grows it a stage at a time); a wild
/// cotton plant regrows back down to its ripe stage 0 (reset above ripe); farmed cotton does both, up from its seedling and
/// back down from its picked stage. <see cref="Farming.CropHarvest"/> runs it.
/// </summary>
public sealed record HarvestProfile(LootTable Loot, byte Ripe, byte Reset)
{
    /// <summary>Whether a cell in <paramref name="state"/> can be harvested now.</summary>
    public bool IsRipe(byte state) => state == Ripe;

    /// <summary>The stage one growth step takes <paramref name="state"/> to: one stage up toward <see cref="Ripe"/> when
    /// it sits below it, straight back to <see cref="Ripe"/> from a stage above it (a picked cotton plant), and
    /// <paramref name="state"/> itself once ripe.</summary>
    public byte NextStage(byte state) => state < Ripe ? (byte)(state + 1) : Ripe;

    /// <summary>The stage <paramref name="stages"/> growth steps take <paramref name="state"/> to, stopping at <see cref="Ripe"/>.</summary>
    public byte Advance(byte state, int stages)
    {
        for (var i = 0; i < stages && !IsRipe(state); i++) state = NextStage(state);
        return state;
    }
}
