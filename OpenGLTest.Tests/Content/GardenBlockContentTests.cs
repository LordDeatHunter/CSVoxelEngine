using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Loot;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden.Statues;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The Lost Garden's blocks as blocks a player owns: whatever a conquered garden lets itself be mined for is itself
/// obtainable, every block with an item is listed under a name of its own with something to draw, and the pieces that only
/// mean something inside a puzzle or a gate are never listed.
/// </summary>
public sealed class GardenBlockContentTests
{
    public GardenBlockContentTests() => TestContent.EnsureLoaded();

    private static readonly string[] Families = ["garden_", "petrified_", "broken_statue"];

    private static BlockType[] GardenBlocks() =>
        ContentRegistry.BlockIds.Where(b => Families.Any(f => b.Key.StartsWith(f, StringComparison.Ordinal)))
            .Select(b => BlockType.ById[b.Value]!).ToArray();

    // What mining the block gives; a two-cell block drops through its lower half (TallBlock.LowerOf)
    private static List<ushort> DropsOf(BlockType type)
    {
        var drops = new List<ushort>();
        DropManager.RollLoot(TallBlock.LowerOf(type.Id), new LootContext(0, 0, 0), drops);
        return drops;
    }

    [Fact]
    public void WhateverCanBeMinedGivesItselfOrTheThingItIsPickedAs()
    {
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        // The small key's block is only ever the model the garden pass draws
        var key = ContentRegistry.RequireBlock("garden_key").Id;
        var minable = GardenBlocks().Where(t => !t.Unbreakable && t.Id != key).ToArray();
        Assert.NotEmpty(minable);
        foreach (var type in minable)
        {
            var drops = DropsOf(type);
            Assert.True(drops.Count > 0, $"{type.Name} gives nothing");
            Assert.All(drops, id => Assert.True(Inventory.CategoryOf(id) != null, $"{type.Name} gives a thing nobody can hold"));
            Assert.DoesNotContain(dirt, drops);

            var pick = BlockType.PickId(type.Id);
            if (BlockType.ById[pick]!.HasItem)
                Assert.True(drops.All(id => id == pick), $"{type.Name} is picked as {BlockType.ById[pick]!.Name} but gives something else");
        }
    }

    [Fact]
    public void EveryListedOneHasANameOfItsOwnAndSomethingToDraw()
    {
        var listed = CreativeCatalog.Entries([InventoryCategory.Blocks], Inventory.Empty()).ToDictionary(e => e.Id, e => e.Name);
        var held = GardenBlocks().Where(t => t.HasItem).ToArray();
        Assert.NotEmpty(held);
        foreach (var type in held)
        {
            Assert.True(listed.TryGetValue(type.Id, out var name), $"{type.Name} has an item the catalog does not list");
            Assert.False(string.IsNullOrWhiteSpace(name) || name == type.Name, $"{type.Name} has no proper name");
            Assert.True(listed.Values.Count(n => n == name) == 1, $"two blocks are listed as {name}");
            Assert.True(BlockCubeCache.WholeModel(type).Quads.Count > 0, $"{type.Name} has no icon");
        }
    }

    [Fact]
    public void NoPieceOfAPuzzleOrAGateIsListed()
    {
        ushort[] pieces =
        [
            GardenPalette.GateLeaves, .. GardenPalette.GateHearts, GardenPalette.StatueUpper,
            .. Enum.GetValues<StatueSign>().Select(GardenPalette.StatueOf),
            .. GardenPuzzleBlocks.Flowers.Select(f => f.Upper),
            GardenPuzzleBlocks.Button, GardenPuzzleBlocks.ButtonHidden, GardenPuzzleBlocks.PullStone,
            GardenPuzzleBlocks.ClimbingVine, GardenPuzzleBlocks.BouncePad, WaterfallBlocks.Pedestal,
            ContentRegistry.RequireBlock("garden_key").Id,
        ];
        Assert.All(pieces, id => Assert.False(BlockType.ById[id]!.HasItem, $"{BlockType.ById[id]!.Name} is listed"));
    }
}
