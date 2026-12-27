using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// What burns is a rule over the content, not a list: everything that sounds or grows as wood burns unless its file
/// says no, leaves and plants are kindling that goes faster than the wood they hang on, the ground never burns, and
/// the <c>flammable</c> field reads as a flag, a pair or an object (<see cref="BurnRules"/>).
/// </summary>
public sealed class BurnRulesTests
{
    public BurnRulesTests() => TestContent.EnsureLoaded();

    private static BurnProfile? Burn(string name) => ContentRegistry.RequireBlock(name).Burn;

    [Fact]
    public void NoWoodenBlockIsForgotten()
    {
        var blocks = Path.Combine(AppContext.BaseDirectory, "assets", "data", "blocks");
        foreach (var type in BlockType.Types.Values.Where(t => BurnRules.IsWood(t.Sfx) && t.Burn == null))
        {
            // What a fire could not take out whole is left alone by the rule
            if (type.Unbreakable || BlockType.SiteLockedById[type.Id] || BlockType.IsFluid(type.Id)
                || type.Renderer is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart)
                continue;
            // Nor does fire take what stands in water: the twin a block becomes there has no file of its own
            if (type.Name.EndsWith(FloodedBlocks.TwinSuffix)) continue;
            // Anything else of wood that does not burn says so in its own file
            var file = Path.Combine(blocks, type.Name + ".json");
            Assert.True(File.Exists(file) && Regex.IsMatch(File.ReadAllText(file), "\"flammable\"\\s*:\\s*false"),
                $"{type.Name} is wood but neither burns nor says \"flammable\": false");
        }
    }

    [Fact]
    public void WoodBurnsWithoutBeingKindlingAndLeavesAshBehind()
    {
        foreach (var type in BlockType.Types.Values.Where(t => BurnRules.IsWood(t.Sfx) && t.Burn != null))
        {
            if (type.Burn!.Kindling) continue;
            Assert.True(type.Burn.AshChance > 0f, $"{type.Name} burns as wood and leaves no ash");
        }
        Assert.False(Burn("oak_planks")!.Kindling);
        Assert.False(Burn("oak_log")!.Kindling);
    }

    [Fact]
    public void EveryTreeBurnsItsLeavesFasterAndEasierThanItsWood()
    {
        Assert.NotNull(BlockType.BurnById[TreeSpeciesRegistry.Require("oak").LeavesId]);
        foreach (var species in TreeSpeciesRegistry.All)
        {
            var wood = BlockType.BurnById[species.WoodId];
            if (wood == null || !species.HasLeaves) continue; // a cactus is no firewood
            var leaf = BlockType.BurnById[species.LeavesId];
            if (leaf == null) continue; // a mushroom's cap is no leaf
            Assert.True(leaf.Kindling, $"{species.Name}'s leaves are no kindling");
            Assert.True(leaf.BurnSeconds < wood.BurnSeconds, $"{species.Name}'s leaves outlast its wood");
            Assert.True(leaf.Catch >= wood.Catch, $"{species.Name}'s leaves catch worse than its wood");
        }
    }

    [Theory]
    [InlineData("grass")]
    [InlineData("dirt")]
    [InlineData("stone")]
    [InlineData("sand")]
    public void TheGroundNeverBurns(string name) => Assert.Null(Burn(name));

    [Fact]
    public void TheFieldReadsAsAFlagAPairOrAnObject()
    {
        static FlammableDefinition Read(string json) =>
            JsonSerializer.Deserialize<BlockDefinition>($"{{ \"flammable\": {json} }}",
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Flammable!;

        Assert.True(Read("true").Burns);
        Assert.False(Read("false").Burns);
        var pair = Read("[0.25, 12]");
        Assert.True(pair.Burns);
        Assert.Equal(0.25f, pair.Catch);
        Assert.Equal(12f, pair.Burn);
        var full = Read("{ \"catch\": 0.5, \"burn\": 3, \"ash\": 0.1, \"kindling\": true, \"spills\": true }");
        Assert.Equal((0.5f, 3f, 0.1f, true, true), (full.Catch, full.Burn, full.Ash, full.Kindling, full.Spills));
    }

    [Fact]
    public void ADeclaredBlockTakesItsOwnNumbersAndABadOneIsRefused()
    {
        var plant = new BlockDefinition { Flammable = true };
        var kindling = BurnRules.Resolve(plant, "hit_grass", BlockRenderer.Model, "plant")!;
        Assert.True(kindling.Kindling);

        var own = BurnRules.Resolve(new BlockDefinition { Flammable = new FlammableDefinition { Catch = 0.1f, Burn = 99f } },
            "hit_grass", BlockRenderer.Model, "own")!;
        Assert.Equal((0.1f, 99f), (own.Catch, own.BurnSeconds));
        // Said to burn slower than the default wood: it does
        Assert.True(own.BurnSeconds > BurnRules.Resolve(new BlockDefinition(), SfxLibrary.WoodGroup, BlockRenderer.Model, "wood")!.BurnSeconds);

        Assert.Null(BurnRules.Resolve(new BlockDefinition { Flammable = false }, SfxLibrary.WoodGroup, BlockRenderer.Model, "no"));
        Assert.Null(BurnRules.Resolve(new BlockDefinition(), "hit_stone", BlockRenderer.Model, "stone"));
        Assert.Throws<InvalidOperationException>(() => BurnRules.Resolve(
            new BlockDefinition { Flammable = new FlammableDefinition { Catch = 1.5f } }, "hit_grass", BlockRenderer.Model, "bad"));
        Assert.Throws<InvalidOperationException>(() => BurnRules.Resolve(
            new BlockDefinition { Flammable = new FlammableDefinition { Burn = 0f } }, "hit_grass", BlockRenderer.Model, "bad"));
    }

    [Fact]
    public void WoodThatCouldNotBurnAwayWholeIsLeftAlone()
    {
        Assert.Null(BurnRules.Resolve(new BlockDefinition { Unbreakable = true }, SfxLibrary.WoodGroup, BlockRenderer.Model, "u"));
        Assert.Null(BurnRules.Resolve(new BlockDefinition { SiteLocked = true }, SfxLibrary.WoodGroup, BlockRenderer.Model, "s"));
        Assert.Null(BurnRules.Resolve(new BlockDefinition(), SfxLibrary.WoodGroup, BlockRenderer.MultiblockPart, "m"));
    }
}
