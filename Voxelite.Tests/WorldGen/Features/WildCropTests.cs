using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>Wild crops (<see cref="WildCropGenerator"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WildCropTests : IDisposable
{
    public WildCropTests() => TestContent.EnsureLoaded();

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Fact]
    public void BreakingAWildCropYieldsAPlantThatCraftsIntoSeedsThatPlantACrop()
    {
        foreach (var wild in WildCropGenerator.Blocks)
        {
            var drops = new List<ushort>();
            DropManager.RollLoot(wild, new LootContext(5, 40, -3), drops);
            var plant = Assert.Single(drops.Distinct());
            var seeds = ContentRegistry.Recipes
                .Where(r => r.Ingredients.Length == 1 && r.Ingredients[0].Accepts(plant))
                .Select(r => ItemRegistry.TryGet(r.ResultId))
                .Where(item => item?.UseAction == ItemUseAction.PlantCrop)
                .ToList();
            Assert.NotEmpty(seeds);
            Assert.All(seeds, item => Assert.NotNull(BlockType.ById[item!.UseBlockId]!.Harvest));
        }
    }
}
