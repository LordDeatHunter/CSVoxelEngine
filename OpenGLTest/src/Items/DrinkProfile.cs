namespace VoxelEngine.Items;

/// <summary>What a drink does to whoever drinks it, compiled from the item's <c>drink</c> object.</summary>
/// <param name="Effect">The status effect it gives, by file name.</param>
/// <param name="Seconds">How long that lasts.</param>
public sealed record DrinkProfile(string Effect, float Seconds);
