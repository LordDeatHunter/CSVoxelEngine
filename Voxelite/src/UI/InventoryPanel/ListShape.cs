namespace VoxelEngine.UI.InventoryPanel;

/// <summary>What the [E] panel's inventory list needs to lay itself out: how many entries it shows and whether as a grid of
/// cells (<see cref="InventoryGridLayout"/>) or a list of rows. Both show the same entries in the same order; an index
/// names the same one in either.</summary>
public readonly record struct ListShape(int Count, bool Grid);
