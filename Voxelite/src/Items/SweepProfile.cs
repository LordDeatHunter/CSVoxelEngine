namespace VoxelEngine.Items;

/// <summary>A scythe's sweep (an item's <c>sweep</c>): how many columns around a broken block it reaches and the tag of
/// the blocks it cuts (<see cref="Interaction.ScytheSweep"/>).</summary>
public sealed record SweepProfile(int Radius, string Tag);
