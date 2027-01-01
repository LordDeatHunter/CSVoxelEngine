namespace VoxelEngine.Items;

/// <summary>What one drink out of a vessel by the ml takes and gives, compiled from the vessel's <c>drink</c> object.</summary>
/// <param name="Liquid">The liquid that is drunk, a molten material's file name.</param>
/// <param name="Ml">How much one held right-click drinks; a vessel with less left is not drunk from.</param>
/// <param name="Heals">The health it restores.</param>
public sealed record SipProfile(string Liquid, int Ml, int Heals);
