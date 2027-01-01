using Voxelite.Items;

namespace Voxelite.Content.Loot;

/// <summary>One rolled loot result: an item id and how many, and for a piece of gear the rarity it rolled
/// (null for everything that has none).</summary>
public readonly record struct LootStack(ushort Item, int Count, Rarity? Rarity);
