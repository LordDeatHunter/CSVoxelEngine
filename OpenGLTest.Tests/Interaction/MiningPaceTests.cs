using System;
using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The mining pace as relations over the shipped tools and blocks (docs/agents/recipes-and-metalworks.md,
/// "Progression pacing"): each pickaxe and axe tier clears hardness clearly faster than the one below it, every ore
/// breaks in one to three seconds with the weakest pickaxe that may mine it, and the common early blocks are quick
/// with the first tools.
/// </summary>
public sealed class MiningPaceTests
{
    public MiningPaceTests() => TestContent.EnsureLoaded();

    /// <summary>The tool metals, weakest first (gold is the fast, weak exception and stands apart).</summary>
    private static readonly string[] Ladder =
        ["primitive", "tin", "copper", "lead", "bronze", "silver", "iron", "steel", "vulcanite", "magmasteel"];

    private static Item ItemOf(string name) => ContentRegistry.RequireItem(name);

    // Seconds of hitting a full block of `id` takes with `held`: its hits at the item's block-hit gap
    private static float BreakSeconds(ushort id, Item? held)
    {
        var hits = MathF.Ceiling(Mining.HardnessOf(id, Mining.FullCubeState) / Mining.BlockDamage(held, id));
        return hits * Mining.BlockHitGapSeconds(held);
    }

    // Hardness cleared per second, the pace a tool mines at whatever the block
    private static float Pace(Item tool) => Mining.BlockDamage(tool) / Mining.BlockHitGapSeconds(tool);

    [Theory]
    [InlineData("pickaxe")]
    [InlineData("axe")]
    public void EachToolTierMinesClearlyFasterThanTheOneBelow(string tool)
    {
        for (var i = 1; i < Ladder.Length; i++)
        {
            var lower = ItemOf($"{Ladder[i - 1]}_{tool}");
            var upper = ItemOf($"{Ladder[i]}_{tool}");
            Assert.True(Pace(upper) >= Pace(lower) * 1.15f, $"{upper.Name} {Pace(upper):0.0}/s over {lower.Name} {Pace(lower):0.0}/s");
        }
    }

    [Fact]
    public void EveryOreBreaksInOneToThreeSecondsWithTheWeakestPickaxeThatMinesIt()
    {
        var picks = Ladder.Select(metal => ItemOf($"{metal}_pickaxe")).ToList();
        var ores = BlockType.Types.Values.Where(b => b.Name.EndsWith("_ore", StringComparison.Ordinal) && b.RequiresTool).ToList();
        Assert.NotEmpty(ores);
        foreach (var ore in ores)
        {
            var pick = picks.FirstOrDefault(p => Mining.CanMine(ore.Id, p));
            Assert.NotNull(pick);
            var seconds = BreakSeconds(ore.Id, pick);
            Assert.True(seconds is >= 1f and <= 3.2f, $"{ore.Name}: {seconds:0.00} s with {pick!.Name}");
        }
    }

    [Fact]
    public void TheCommonEarlyBlocksAreQuickWithTheFirstTools()
    {
        foreach (var soft in new[] { "dirt", "grass", "sand", "gravel" })
            Assert.True(BreakSeconds(ContentRegistry.RequireBlock(soft).Id, null) <= 2f, $"{soft} by hand");
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.True(BreakSeconds(stone, ItemOf("primitive_pickaxe")) <= 2f);
        // A tree falls to one cut at its root: the first metal axe takes a few seconds, not a minute
        Assert.True(BreakSeconds(ContentRegistry.RequireBlock("oak_log").Id, ItemOf("copper_axe")) <= 3.5f);
    }
}
