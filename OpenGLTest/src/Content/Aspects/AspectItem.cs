namespace VoxelEngine.Content.Aspects;

/// <summary>One item that carries an aspect.</summary>
/// <param name="Id">The item or block id.</param>
/// <param name="Count">How many of it one study spends.</param>
public readonly record struct AspectItem(ushort Id, int Count);
