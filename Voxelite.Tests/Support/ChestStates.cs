using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Tests.Support;

/// <summary>Chest cell states as generation writes them: the tier with <see cref="ChestProfile.SealedBit"/>, so the
/// chest rolls its loot like one found in the world (a placed chest never carries the bit).</summary>
internal static class ChestStates
{
    /// <summary>A generated chest's state at <paramref name="tier"/>, to OR a facing onto.</summary>
    public static byte Generated(int tier) => (byte)(ChestProfile.TierState(tier) | ChestProfile.SealedBit);
}
