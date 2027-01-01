using System.Runtime.CompilerServices;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// The blocks a fluid stands in and flows through as if their cell were air (a block file's <c>floods</c>: a water
/// wheel's cells). Such a block is two ids: itself while its cell is dry, and a flooded twin the loader makes
/// (<see cref="FloodedTwinExpander"/>), whose state byte holds the fluid's own state (<see cref="FluidState"/>) over the
/// block's: <c>own + states * fluid</c>. Everything about fluids (the simulation, the surface, the flow, the mesher, the
/// wake of a loaded chunk) asks <see cref="See"/> what a cell holds to it, plain fluid or plain air, so the block never
/// swallows, makes or holds back a drop; everything else sees an ordinary solid block. Pure table reads, any thread.
/// </summary>
public static class FloodedBlocks
{
    /// <summary>What the loader adds to a block's name for its flooded twin.</summary>
    public const string TwinSuffix = "_flooded";

    /// <summary>The states a fluid cell has (<see cref="FluidState"/>: a source, seven flowing levels and falling), which a
    /// twin's state byte must hold beside the block's own.</summary>
    public const int FluidLevels = FluidState.Falling + 1;

    /// <summary>Whether a fluid stands in and flows through this block, dry or flooded.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsFloodable(ushort id) => BlockType.FloodFluidById[id] != 0;

    /// <summary>Whether this block is the flooded twin of another: its cell holds fluid.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsFlooded(ushort id) => BlockType.DryIdById[id] != 0;

    /// <summary>The block itself for its flooded twin, and any other id as it is.</summary>
    public static ushort DryOf(ushort id) => BlockType.DryIdById[id] is not 0 and var dry ? dry : id;

    /// <summary>The part of the state byte that is the block's own, without the fluid's level.</summary>
    public static byte OwnState(ushort id, byte state) =>
        IsFlooded(id) ? (byte)(state % BlockType.FloodStatesById[id]) : state;

    /// <summary>Turns a cell's id and state into what the cell is to a fluid: a flooded twin the fluid at its level, a dry
    /// one air. Every other cell stays what it is.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void See(ref ushort id, ref byte state)
    {
        if (!IsFloodable(id)) return;
        state = IsFlooded(id) ? (byte)(state / BlockType.FloodStatesById[id]) : (byte)0;
        id = IsFlooded(id) ? BlockType.FloodFluidById[id] : BlockType.Air;
    }

    /// <summary><see cref="See"/> as <paramref name="fluid"/> sees it: a dry block that takes another fluid only (water's
    /// wheel to lava) is the solid block it is.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SeeAs(ushort fluid, ref ushort id, ref byte state)
    {
        if (IsFloodable(id) && (IsFlooded(id) || BlockType.FloodFluidById[id] == fluid)) See(ref id, ref state);
    }

    /// <summary>
    /// What a cell holding the floodable block <paramref name="id"/> in <paramref name="state"/> becomes when a fluid step
    /// writes <paramref name="fluid"/> at <paramref name="level"/> (or air) into it: the same block flooded at that level,
    /// or dry. False for a cell that is not floodable, or for a write it cannot take (another fluid, a block), which
    /// replaces the cell like any other.
    /// </summary>
    public static bool TryFill(ref ushort id, ref byte state, ushort fluid, byte level)
    {
        if (!IsFloodable(id) || (fluid != BlockType.Air && fluid != BlockType.FloodFluidById[id])) return false;
        var own = OwnState(id, state);
        var dry = DryOf(id);
        id = fluid == BlockType.Air ? dry : BlockType.FloodedIdById[dry];
        state = fluid == BlockType.Air ? own : (byte)(own + BlockType.FloodStatesById[id] * level);
        return true;
    }
}
