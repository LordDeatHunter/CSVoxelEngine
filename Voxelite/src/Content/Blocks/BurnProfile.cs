namespace VoxelEngine.Content.Blocks;

/// <summary>
/// How a flammable block burns, from its JSON <c>flammable</c> or the wood rule (<see cref="BurnRules"/>); a block
/// with none never burns or carries fire.
/// </summary>
/// <param name="Catch">How easily a spreading fire lights it, 0..1 (a strike always does).</param>
/// <param name="BurnSeconds">How long it burns before it is gone, on average.</param>
/// <param name="AshChance">The chance it leaves an ash behind.</param>
/// <param name="Kindling">Whether a fire spell or a burning body lights it, and a fire they lit spreads to it
/// (leaves, plants, cloth; never worked wood, which only a struck fire takes).</param>
/// <param name="Spills">Whether it rolls its own loot as it burns away (a crate's load).</param>
public sealed record BurnProfile(float Catch, float BurnSeconds, float AshChance, bool Kindling, bool Spills);
