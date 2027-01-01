namespace VoxelEngine.UI.Crafting;

/// <summary>The answer a crafting row gives after it made something: the item, how many and when.</summary>
public readonly record struct CraftMade(ushort Id, int Count, float Time);
